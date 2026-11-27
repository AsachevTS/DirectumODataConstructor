using System.Reflection;
using System.Text.Json;

var asm = typeof(DirectumODataConstructor.ViewModels.MainViewModel).Assembly;
var core = typeof(DirectumODataConstructor.Core.Query.QueryMode).Assembly;

var types = asm.GetTypes().Concat(core.GetTypes())
    .Where(t => t.IsPublic && !t.IsEnum && !t.IsNested)
    .Where(t => t.Namespace?.StartsWith("DirectumODataConstructor") == true)
    .ToArray();

string TypeName(Type t)
{
    var n = Nullable.GetUnderlyingType(t) ?? t;
    if (n.IsGenericType)
    {
        var def = n.GetGenericTypeDefinition();
        var args = n.GetGenericArguments().Select(TypeName);
        if (def == typeof(IReadOnlyList<>) || def == typeof(List<>))
            return "list<" + args.First() + ">";
        if (def == typeof(IEnumerable<>)) return "list<" + args.First() + ">";
    }
    return n.Name;
}

var map = new Dictionary<string, Dictionary<string, string>>();
foreach (var t in types)
{
    var d = new Dictionary<string, string>();
    foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        d[p.Name] = TypeName(p.PropertyType);
    map[t.Name] = d;
}
Console.WriteLine(JsonSerializer.Serialize(map));
