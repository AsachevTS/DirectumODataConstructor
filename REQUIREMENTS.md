# Чек-лист требований ТЗ → реализация

| № | Требование ТЗ | Где реализовано |
|---|---|---|
| 1 | Ввод полного URL `$metadata`, логина и пароля; кнопка «Получить метаданные» | `MainWindow.xaml` (панель подключения), `MainViewModel.LoadMetadataAsync` |
| 2 | Пароль скрыт, доступно временное отображение | `MainWindow.xaml` (PasswordBox + ToggleButton «показать») |
| 3 | Нет логина/пароля → запрос без Basic | `MetadataService.BuildAuthHeader` возвращает null |
| 4 | `Authorization: Basic <значение>` — схема, пробел, значение | `MetadataService` п. `AuthenticationHeaderValue("Basic", ...)` |
| 5 | Безопасный разбор CSDL OData 4 (Schema/Namespace/EntityContainer/EntitySet/EntityType/ComplexType, Key/PropertyRef, Property, NavigationProperty, NavigationPropertyBinding, BaseType, Collection, Nullable, ContainsTarget, HasStream) | `Core/CsdlParser.cs` (XDocument + защита от DTD/XXE: `DtdProcessing.Prohibit`, `XmlResolver = null`) |
| 6 | Разрешение полных имён типов, алиасов, нескольких Namespace; защита от циклов BaseType и отсутствующего BaseType | `CsdlParser.Resolve*`, `MetadataModel.TryGetType` |
| 7 | Цепочка BaseType: наследуемые ключи, обычные и навигационные свойства | `MetadataModel.GetProperties/GetNavigation` (рекурсивный обход с HashSet) |
| 8 | Корень запроса — из EntitySet (`Name`), тип — `EntityType`; имена не «облагороживать» | `CsdlEntitySet`, `Core/UrlBuilder.cs` использует `Set.Name` как есть |
| 9 | Дерево сущностей и зависимостей с поиском, ленивое раскрытие | `MainViewModel.Entities`, `EntityNode`, виртуализация в WPF (`TreeView` + `HierarchicalDataTemplate`) |
| 10 | Кнопки «Фильтр», «Вывод», «Сортировка», «Пропустить», «Ограничить», «Количество» + настройки текущего параметра | `MainWindow.xaml` правая колонка, `ParametersPanel` |
| 11 | `$select` — множественный выбор, поиск, «Выбрать всё» / «Снять выделение» | `SelectEditorViewModel` |
| 12 | Явного выбора нет → параметр не добавляется | `UrlBuilder`: `Select.Count > 0` |
| 13 | `$expand`: связи отдельно от обычных свойств; одиночные через запятую; вложенные — в скобках; без дублирования верхнего уровня | `ExpandNode` + `UrlBuilder.BuildExpand` |
| 14 | Не генерировать связи с обязательным type-cast без согласованного синтаксиса | `NavigationProperty.IsBindableWithoutCast` → помечено «требует cast» и не выбирается |
| 15 | Предупреждение при глубине `$expand` > 5, без универсального жёсткого запрета | `Warnings.ExpandDepth` |
| 16 | `$orderby` — несколько свойств, asc/desc, изменение порядка | `OrderEditorViewModel` (MoveUp/MoveDown, переключатель направления) |
| 17 | `$skip` — неотрицательное целое; без сортировки предупредить о нестабильных страницах | `Validator.Skip*`, `Warnings.SkipWithoutOrderBy` |
| 18 | `$top` — неотрицательное целое; не добавлять без явного ввода; предупредить о большом ответе | `Validator.Top*`, `Warnings.UnboundedRequest` |
| 19 | `$count=true`; `@odata.count` и длина `value` показываются отдельно, не приравниваются | `ResultPanelViewModel` |
| 20 | `$filter`: операции сравнения, `and/or/not`, арифметика `add sub mul div mod`, функции строк/дат/чисел, `cast` | `Core/Expression.cs`, `ExpressionEditor` |
| 21 | Строки в одинарных кавычках, внутренний апостроф удваивается | `LiteralSerializer.String` |
| 22 | Числа без локальной запятой, `Int64` без потери точности, `Boolean` true/false, `DateTimeOffset` со смещением, `GUID` по формату | `LiteralSerializer` |
| 23 | Компоненты URL кодируются отдельно от OData-экранирования | `UrlEncoder.Segment` / `QueryValue` (два разных уровня) |
| 24 | Предупреждение при вложенности функций/`cast` > 15 | `Warnings.FunctionDepth` (порог настраивается) |
| 25 | Запрос по идентификатору: `/ISimpleDocuments(79)` | `QueryMode.ById` |
| 26 | Навигация к записи дочерней коллекции: `/ISupAgreements(83)/Versions(51)` | `QueryMode.ChildRecord` |
| 27 | `$value` — завершающий сегмент пути, в этом режиме параметры списка отключаются | `UrlBuilder` ветка `Mode == Value` |
| 28 | Не объявлять каждую ссылку бинарной; неподтверждённые варианты блокировать с пояснением | `NavigationProperty.BinarySupport = Unknown` → `IsBlocked` |
| 29 | Заголовки показываются отдельно от URL, без пароля и `Authorization` в копируемом тексте | `HeadersPanelViewModel` |
| 30 | «Проверить запрос» — отдельная кнопка, без скрытого добавления `$top`/правки URL | `MainViewModel.TestQueryAsync` (URL берётся как есть) |
| 31 | Показывать статус, длительность, JSON в читаемом виде, наличие `@odata.nextLink`, счётчики | `ResultPanelViewModel` |
| 32 | Ошибки: недоступность, тайм-аут, TLS, 401/403, прочие HTTP, некорректные метаданные — различать | `Core/HttpErrorClassifier.cs` |
| 33 | Отмена, тайм-аут, потоковое ограничение памяти/объёма ответа; при усечении — явно сообщить | `ResponseReader` (лимит 8 МиБ, чанки) |
| 34 | Пустой/одиночный ответ без массива `value` | `ResultPanelViewModel` разбирает оба случая |
| 35 | Ничего не сохраняется автоматически (результаты, метаданные, пароли, значения фильтров) | Нет хранилища; только `InMemory` состояние сессии |
| 36 | Смена коллекции/режима не удаляет несовместимые настройки молча — подтверждение сброса | `MainViewModel.OnSelectionChanged` → диалог |
| 37 | Невалидный запрос не отправляется и не копируется; причина видна | `Validator` → кнопки `CanExecute` |
| 38 | Предупреждение о конфиденциальных значениях рядом с копированием | `FooterPanel` (иконка + текст) |
| 39 | Неподдерживаемые `$ref, $crossjoin, $all, $entity, $search` — не генерируются | `ReservedParams` (отсутствуют в UI) |
| 40 | Корпоративный стиль Directum RX | `Themes/DirectumStyles.xaml`, прототип `prototype/index.html` |
| 41 | Windows 10/11, C#, WPF, .NET | `DirectumODataConstructor.csproj` (`net8.0-windows`) |
| 42 | Поставка: приложение, исходники, инструкция сборки/запуска, инструкция пользователя, автотесты | `DirectumODataConstructor.sln`, `README.md`, `docs/UserGuide.md`, `tests/` |
| 43 | Развёртка готового exe самим собой: приложение копирует себя в постоянную папку и работает оттуда | `Core/Deployment/SelfDeployer.cs`, `Core/Deployment/DeploymentPaths.cs`, режимы `--install` в `App.xaml.cs` |
| 44 | Ярлык на рабочем столе (и в меню «Пуск»), установка без прав администратора | `Core/Deployment/SelfDeployer.Install`, `Wpf/Installation/WScriptShortcutWriter.cs`, кнопка «Установить на компьютер» |
