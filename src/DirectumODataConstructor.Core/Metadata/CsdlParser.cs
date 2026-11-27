using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace DirectumODataConstructor.Core.Metadata;

public sealed class CsdlParseException : Exception
{
    public CsdlParseException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Безопасный разбор CDSL OData 4.
/// Внешние сущности и DTD запрещены: XmlResolver = null, DtdProcessing.Prohibit,
/// ограничение на размер документа и глубину.
/// </summary>
public static class CsdlParser
{
    private const int MaxDocumentChars = 64 * 1024 * 1024;

    public static MetadataModel Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
            throw new CsdlParseException("Ответ метаданных пуст.");

        if (xml.Length > MaxDocumentChars)
            throw new CsdlParseException($"Документ метаданных слишком велик ({xml.Length} символов).");

        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 0,
                MaxCharactersInDocument = MaxDocumentChars,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };

            using var stringReader = new StringReader(xml);
            using var xmlReader = XmlReader.Create(stringReader, settings);
            doc = XDocument.Load(xmlReader, LoadOptions.None);
        }
        catch (XmlException ex)
        {
            throw new CsdlParseException(
                "Метаданные не являются корректным XML. Проверьте адрес $metadata и права доступа.", ex);
        }

        var root = doc.Root;
        if (root is null || (root.Name.LocalName != "Edmx" && root.Name.LocalName != "Schema"))
            throw new CsdlParseException("Корневой элемент не Edmx: это не документ CSDL OData.");

        var model = new MetadataModel();
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);

        // Schema лежит внутри edmx:DataServices; усечённые документы кладут её прямо в корень.
        var schemas = root.Name.LocalName == "Schema"
            ? new List<XElement> { root }
            : root.Elements().Where(e => e.Name.LocalName == "DataServices")
                  .SelectMany(e => e.Elements().Where(x => x.Name.LocalName == "Schema"))
                  .ToList();

        // Пустой DataServices — валидный, хоть и бесполезный, документ: возвращаем пустую модель,
        // а не падаем. Диагностику даёт признак `IsEmpty`, а не исключение.
        if (schemas.Count == 0)
            return model;

        // Первый проход: пространства имён и алиасы.
        foreach (var schema in schemas)
        {
            var ns = (string?)schema.Attribute("Namespace");
            if (string.IsNullOrWhiteSpace(ns)) continue;
            var alias = (string?)schema.Attribute("Alias");
            if (!string.IsNullOrWhiteSpace(alias) && !aliases.ContainsKey(alias!))
                aliases[alias!] = ns!;
        }

        // Алиасы сохраняются в модели: DRX.IEmployee и DirectumRX.IEmployee должны указывать на один тип.
        foreach (var pair in aliases)
            model.AddAlias(pair.Key, pair.Value);

        string Resolve(string? rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return string.Empty;

            var name = rawName!.Trim();
            var isCollection = false;
            if (name.StartsWith("Collection(", StringComparison.Ordinal) && name.EndsWith(")", StringComparison.Ordinal))
            {
                isCollection = true;
                name = name["Collection(".Length..^1].Trim();
            }

            if (name.Contains('.'))
            {
                var dot = name.IndexOf('.');
                var head = name[..dot];
                if (aliases.TryGetValue(head, out var ns))
                    name = ns + name[dot..];
            }
            else
            {
                // Неквалифицированное имя: пробуем единственную схему.
                if (schemas.Count == 1)
                {
                    var ns = (string?)schemas[0].Attribute("Namespace");
                    if (!string.IsNullOrWhiteSpace(ns)) name = ns + "." + name;
                }
            }

            return isCollection ? "Collection(" + name + ")" : name;
        }

        EdmTypeRef MakeTypeRef(string? rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                return new EdmTypeRef("Edm.String");

            var resolved = Resolve(rawName);
            var isCollection = false;
            if (resolved.StartsWith("Collection(", StringComparison.Ordinal))
            {
                isCollection = true;
                resolved = resolved["Collection(".Length..^1];
            }
            return new EdmTypeRef(resolved, isCollection);
        }

        // Второй проход: типы.
        foreach (var schema in schemas)
        {
            var ns = (string?)schema.Attribute("Namespace") ?? string.Empty;

            foreach (var et in schema.Elements().Where(e => e.Name.LocalName == "EntityType"))
            {
                var name = (string?)et.Attribute("Name");
                if (string.IsNullOrWhiteSpace(name)) continue;

                var baseType = et.Attribute("BaseType") is { } bt ? Resolve(bt.Value) : null;
                var entity = new EdmEntityType(ns + "." + name, baseType)
                {
                    IsAbstract = ParseBool((string?)et.Attribute("Abstract")) ?? false,
                    HasStream = ParseBool((string?)et.Attribute("HasStream")) ?? false,
                };

                foreach (var key in et.Elements().Where(e => e.Name.LocalName == "Key")
                                            .SelectMany(k => k.Elements().Where(p => p.Name.LocalName == "PropertyRef")))
                {
                    var keyName = (string?)key.Attribute("Name");
                    if (!string.IsNullOrWhiteSpace(keyName)) entity.DeclaredKeyNames.Add(keyName!);
                }

                var declaredOn = new DeclarationSource(entity.FullName, false);

                foreach (var p in et.Elements().Where(e => e.Name.LocalName == "Property"))
                {
                    var pName = (string?)p.Attribute("Name");
                    if (string.IsNullOrWhiteSpace(pName)) continue;

                    var isKey = entity.DeclaredKeyNames.Contains(pName!);
                    // По правилам CSDL отсутствие Nullable означает true,
                    // но ключевое свойство не может быть nullable.
                    var nullable = ParseBool((string?)p.Attribute("Nullable")) ?? true;
                    if (isKey) nullable = false;

                    entity.DeclaredProperties.Add(new EdmProperty(
                        pName!, MakeTypeRef((string?)p.Attribute("Type")), nullable, declaredOn, isKey));
                }

                foreach (var n in et.Elements().Where(e => e.Name.LocalName == "NavigationProperty"))
                {
                    var nName = (string?)n.Attribute("Name");
                    if (string.IsNullOrWhiteSpace(nName)) continue;

                    entity.DeclaredNavigation.Add(new EdmNavigationProperty(
                        nName!,
                        MakeTypeRef((string?)n.Attribute("Type")),
                        ParseBool((string?)n.Attribute("Nullable")) ?? true,
                        ParseBool((string?)n.Attribute("ContainsTarget")) ?? false,
                        declaredOn,
                        requiresTypeCast: false,
                        targetEntitySetName: null));
                }

                model.AddEntityType(entity);
            }

            foreach (var ct in schema.Elements().Where(e => e.Name.LocalName == "ComplexType"))
            {
                var name = (string?)ct.Attribute("Name");
                if (string.IsNullOrWhiteSpace(name)) continue;

                var baseType = ct.Attribute("BaseType") is { } bt ? Resolve(bt.Value) : null;
                var complex = new EdmComplexType(ns + "." + name, baseType);
                var declaredOn = new DeclarationSource(complex.FullName, false);

                foreach (var p in ct.Elements().Where(e => e.Name.LocalName == "Property"))
                {
                    var pName = (string?)p.Attribute("Name");
                    if (string.IsNullOrWhiteSpace(pName)) continue;
                    complex.DeclaredProperties.Add(new EdmProperty(
                        pName!,
                        MakeTypeRef((string?)p.Attribute("Type")),
                        ParseBool((string?)p.Attribute("Nullable")) ?? true,
                        declaredOn,
                        isKey: false));
                }

                model.AddComplexType(complex);
            }
        }

        // Третий проход: контейнеры и наборы сущностей.
        foreach (var schema in schemas)
        {
            foreach (var container in schema.Elements().Where(e => e.Name.LocalName == "EntityContainer"))
            {
                foreach (var set in container.Elements().Where(e => e.Name.LocalName == "EntitySet"))
                {
                    var setName = (string?)set.Attribute("Name");
                    var typeRaw = (string?)set.Attribute("EntityType");
                    if (string.IsNullOrWhiteSpace(setName) || string.IsNullOrWhiteSpace(typeRaw)) continue;

                    var typeRef = MakeTypeRef(typeRaw);
                    var entitySet = new EdmEntitySet(setName!, typeRef.FullName);

                    foreach (var binding in set.Elements().Where(e => e.Name.LocalName == "NavigationPropertyBinding"))
                    {
                        // Path может содержать сегменты приведения типа — сохраняем как есть.
                        var path = (string?)binding.Attribute("Path");
                        var target = (string?)binding.Attribute("Target");
                        if (!string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(target))
                            entitySet.NavigationBindings[path!] = target!;
                    }

                    model.AddEntitySet(entitySet);
                }
            }
        }

        if (model.EntitySets.Count == 0)
            throw new CsdlParseException("В метаданных не найдено ни одного EntitySet.");

        LinkBindingsAndCast(model);
        return model;
    }

    /// <summary>
    /// Проставляет навигациям целевой EntitySet и признак обязательного type-cast.
    /// Связь считается требующей приведения, если объявлена на предке,
    /// а целевой тип — производный от объявленного типа навигации.
    /// </summary>
    private static void LinkBindingsAndCast(MetadataModel model)
    {
        foreach (var set in model.EntitySets.Values)
        {
            var setType = model.GetSetEntityType(set);
            if (setType is null) continue;

            foreach (var nav in model.GetNavigation(setType))
            {
                // Привязки читаются только из текущего набора: навигация, объявленная на предке,
                // в разных наборах может вести в разные места.
                if (!set.NavigationBindings.TryGetValue(nav.Name, out var bindingTarget)) continue;
                if (string.IsNullOrWhiteSpace(bindingTarget)) continue;

                nav.TargetEntitySetName ??= bindingTarget;

                var declaredTarget = nav.Type.FullName;
                if (nav.Type.IsPrimitive) continue;

                var targetType = model.TryGetEntityType(declaredTarget);
                if (targetType is null) continue;

                var targetSet = model.TryGetEntitySet(bindingTarget);
                if (targetSet is null) continue;

                var actualType = model.GetSetEntityType(targetSet);
                if (actualType is null || ReferenceEquals(actualType, targetType)) continue;

                // Набор содержит производный тип: для доступа к нему нужен type-cast,
                // синтаксис которого не согласован — связь блокируется.
                if (IsDerivedFrom(model, actualType, targetType))
                    nav.RequiresTypeCast = true;
            }
        }
    }

    private static bool IsDerivedFrom(MetadataModel model, EdmEntityType candidate, EdmEntityType baseType)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = candidate;
        while (current?.BaseTypeFullName is not null && seen.Add(current.FullName))
        {
            if (current.BaseTypeFullName == baseType.FullName) return true;
            current = model.TryGetEntityType(current.BaseTypeFullName);
        }
        return false;
    }

    private static bool? ParseBool(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "true" => true,
            "false" => false,
            _ => null,
        };
    }
}
