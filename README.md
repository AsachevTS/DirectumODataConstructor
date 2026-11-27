# Directum RX — конструктор OData-запросов

Настольное приложение (WPF, .NET 8) для сборки GET-запросов к OData 4 сервису Directum RX.
Загружает `$metadata`, строит дерево наборов сущностей, даёт визуальный редактор параметров
(`$select`, `$expand`, `$filter`, `$orderby`, `$skip`, `$top`, `$count`), показывает итоговый URL
и умеет сразу выполнить запрос с Basic-аутентификацией.

Ручной сборки URL «на глаз» больше не нужно: приложение читает CSDL-схему сервера и подсказывает
только те свойства, которые реально есть у выбранного типа.

---

## Что умеет

| Возможность | Детали |
|---|---|
| Подключение | Полный адрес `$metadata`, логин и пароль (Basic), пароль скрыт с возможностью временно показать |
| Метаданные | Разбор CSDL OData 4: `EntitySet`, `EntityType`, `ComplexType`, `BaseType`, ключи, навигационные свойства |
| Дерево | Наборы сущностей + вложенные связи, поиск по дереву, ленивое раскрытие |
| Режимы запроса | Коллекция, запись по идентификатору, запись дочерней коллекции, бинарное свойство (`/$value`) |
| Параметры | `$select`, `$expand` (с вложенностью), `$filter`, `$orderby`, `$skip`, `$top`, `$count` |
| Типизация значений | Литералы OData формируются по EDM-типу свойства: строки, числа, даты, GUID, логические |
| Предпросмотр | URL в читаемом виде и в percent-encoded виде, готовом к отправке |
| Выполнение | GET с теми же учётными данными, статус, время, размер и тело ответа |
| Диагностика | Проверки до отправки: несуществующие свойства, глубина `$expand`, `$skip` без `$orderby` и др. |

---

## Требования

**Для запуска готовой сборки**
- Windows 10 (1809+) или Windows 11, x64
- .NET 8 Desktop Runtime — если сборка framework-dependent
- либо ничего дополнительно — если публиковали `--self-contained`

**Для сборки из исходников**
- .NET 8 SDK ([скачать](https://dotnet.microsoft.com/download/dotnet/8.0))
- Windows: Visual Studio 2022 (17.8+) — по желанию, для отладки XAML
- Linux/macOS: сборка и тесты работают, запуск WPF-окна — нет (см. ниже)

**Для работы**
- Сетевой доступ к серверу Directum RX по HTTP/HTTPS
- Учётная запись с правами на чтение нужных сущностей

---

## Состав решения

```
DirectumODataConstructor.sln
├── src/
│   ├── DirectumODataConstructor.Core/         # без UI: парсинг CSDL, литералы, URL, HTTP
│   │   ├── Metadata/                          # CsdlParser, EdmModel, типы и связи
│   │   ├── Query/                             # QuerySpec, дерево $filter, парсер выражений
│   │   ├── Serialization/                     # ODataLiteral — литералы по EDM-типу
│   │   ├── Url/                               # ServiceAddress, UrlBuilder, UrlEncoder
│   │   ├── Validation/                        # проверки до отправки
│   │   └── Http/                              # ODataHttpService, классификатор ошибок, чтение ответа
│   ├── DirectumODataConstructor.ViewModels/   # MVVM: MainViewModel, QueryEditor, дерево
│   └── DirectumODataConstructor.Wpf/          # окно, стили, конвертеры (net8.0-windows)
├── tests/
│   ├── DirectumODataConstructor.Tests/          # 166 тестов Core
│   └── DirectumODataConstructor.ViewModels.Tests/  # 19 тестов ViewModels
├── tools/BindingCheck/                        # утилита сверки биндингов XAML со свойствами VM
├── prototype/index.html                       # интерактивный HTML-прототип интерфейса
├── build.cmd / run.cmd / publish.cmd          # сборка, запуск и публикация для Windows
├── docs/РУКОВОДСТВО.md                        # подробное руководство пользователя
└── REQUIREMENTS.md                            # чек-лист «требование ТЗ → где реализовано»
```

Зависимости: только BCL .NET 8. Внешних NuGet-пакетов в рантайме нет — `System.Text.Json`
и `System.Xml.Linq` входят в состав платформы. Тестовые проекты используют xUnit.

---

## Быстрый старт (Windows)

```cmd
:: 1. Распаковать архив или клонировать репозиторий
cd DirectumODataConstructor

:: 2. Собрать
dotnet build DirectumODataConstructor.sln -c Release

:: 3. Запустить
dotnet run --project src\DirectumODataConstructor.Wpf -c Release
```

Или дважды кликнуть `build.cmd`, затем `run.cmd` — там те же команды с проверками.

Готовый exe после сборки:
`src\DirectumODataConstructor.Wpf\bin\Release\net8.0-windows\DirectumODataConstructor.exe`

---

## Сборка

```bash
# восстановление пакетов
dotnet restore DirectumODataConstructor.sln

# сборка всего решения (Debug)
dotnet build DirectumODataConstructor.sln

# сборка в Release
dotnet build DirectumODataConstructor.sln -c Release

# только библиотеки, без WPF (работает на Linux/macOS)
dotnet build src/DirectumODataConstructor.Core
dotnet build src/DirectumODataConstructor.ViewModels
```

### Тесты

```bash
dotnet test tests/DirectumODataConstructor.Tests
dotnet test tests/DirectumODataConstructor.ViewModels.Tests

# всё сразу
dotnet test DirectumODataConstructor.sln
```

Ожидаемый результат: Core — 132 пройденных, ViewModels — 12 пройденных, 0 падений.

### Сборка на Linux / macOS

WPF-проект компилируется на не-Windows благодаря `EnableWindowsTargeting=true` в csproj —
это удобно для CI, но **запустить окно нельзя**, нужен Windows. Проверять логику следует
через тесты Core/ViewModels, а внешний вид — по `prototype/index.html` в браузере.

```bash
dotnet build DirectumODataConstructor.sln   # пройдёт, включая WPF
dotnet test  DirectumODataConstructor.sln   # все тесты зелёные
dotnet run --project src/DirectumODataConstructor.Wpf  # ОШИБКА: WPF требует Windows
```

---

## Публикация (раздача коллегам)

**Вариант 1. Self-contained, один файл** — работает без установленного .NET, ~66 МБ:

```cmd
dotnet publish src\DirectumODataConstructor.Wpf\DirectumODataConstructor.Wpf.csproj ^
  -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -o publish\win-x64
```

**Вариант 2. Framework-dependent** — меньше 1 МБ, но требует .NET 8 Desktop Runtime:

```cmd
dotnet publish src\DirectumODataConstructor.Wpf\DirectumODataConstructor.Wpf.csproj ^
  -c Release -r win-x64 --self-contained false -o publish\win-x64-fx
```

Оба варианта есть в `publish.cmd` (`publish.cmd sc` и `publish.cmd fw`, вторым аргументом —
`x86` при необходимости). Результат — папка с `DirectumODataConstructor.exe`, её можно просто
скопировать на другую машину.

Публикация проверена и на Linux: `win-x64`-сборка собирается, но запускать её всё равно нужно
на Windows.

---

## Развёртывание: самораспаковка и ярлык на рабочем столе

Тот же exe умеет разворачивать себя в постоянную папку пользователя — отдельного установщика,
прав администратора и установки .NET не нужно.

| Что сделать | Что произойдёт |
|---|---|
| Кнопка **«Установить на компьютер»** в шапке окна | Копия приложения в `%LOCALAPPDATA%\DirectumODataConstructor`, ярлык на рабочем столе и в меню «Пуск» |
| `DirectumODataConstructor.exe --install` | То же без окон и вопросов — для сценариев развёртывания; код возврата 0/1 |
| `DirectumODataConstructor.exe --uninstall` | Удаляет ярлыки и папку установки |
| Двойной щелчок по `DirectumODataConstructor-Setup.exe` | Спрашивает подтверждение, разворачивает и запускает установленную копию |

Как это устроено: в self-contained single-file сборке exe уже содержит всё необходимое (рантайм
и библиотеки распаковываются во временную папку при старте), поэтому «развёртка» — это копирование
самого exe в `%LOCALAPPDATA%\DirectumODataConstructor` под каноническим именем
`DirectumODataConstructor.exe` (файлы рядом копируются тоже, если сборка framework-dependent)
и создание ярлыков через COM-объект `WScript.Shell`. Рядом пишется `install.json` с версией
и датой установки.

Повторная установка безопасна: файлы перезаписываются, ярлыки обновляются, ничего не дублируется.
Если ярлык создать не удалось (например, политика запрещает COM), приложение всё равно
разворачивается — замечание попадает в строку состояния, установка не отменяется.

Ярлык: `%USERPROFILE%\Desktop\Конструктор OData-запросов Directum RX.lnk`, в «Пуске» —
папка `Directum RX`. Цель ярлыка — `%LOCALAPPDATA%\DirectumODataConstructor\DirectumODataConstructor.exe`,
рабочая папка — папка установки, значок берётся из самого exe.

Логика развёртывания лежит в `Core/Deployment` и не зависит от WPF: пути, разбор параметров
командной строки, копирование и удаление проверяются обычными юнит-тестами, а COM остаётся
тонкой прослойкой в WPF-проекте (`Installation/WScriptShortcutWriter.cs`).

---

## Установка через скрипты (папка `install/`)

Альтернатива встроенному установщику — PowerShell-скрипты из папки `install/`. Они копируют
`DirectumODataConstructor.exe` из своей папки, поэтому `install.cmd` и `install.ps1` должны лежать
**рядом с exe** (например, в папке `publish\win-x64\`).

| Команда | Что делает |
|---|---|
| `install.cmd` (двойной щелчок) | Копирует exe в `%LOCALAPPDATA%\Programs\DirectumODataConstructor` и создаёт ярлык на рабочем столе |
| `install.cmd -Uninstall` | Удаляет ярлык и exe; папку удаляет только если она после этого пуста |
| `install.ps1 -InstallDir D:\Tools\ODC` | Установка в другую папку (запускать из PowerShell) |

Скрипт снимает метку «загружено из интернета» (Mark of the Web) с копии exe, чтобы Windows не блокировала запуск.
Повторный запуск установки обновляет уже установленную копию и ярлык.

## Как пользоваться

Подробно — в [docs/РУКОВОДСТВО.md](docs/РУКОВОДСТВО.md). Коротко:

1. **Подключение.** Введите адрес вида `https://rx.example.ru/Integration/odata/$metadata`,
   логин и пароль. Нажмите **«Загрузить метаданные»**.
2. **Выбор сущности.** В левом дереве найдите нужный набор (`ISimpleDocuments`, `IEmployees` …)
   или воспользуйтесь поиском.
3. **Параметры.** В правой панели выберите режим (коллекция / по идентификатору / дочерняя
   коллекция / бинарное свойство) и отметьте свойства для `$select`, связи для `$expand`,
   добавьте правила `$filter`, задайте сортировку, `$skip` и `$top`.
4. **URL.** Внизу обновляется готовый адрес — кнопка копирования кладёт его в буфер.
5. **Выполнение.** Кнопка **«Выполнить»** отправляет GET и показывает статус и тело ответа.

Пример получаемого адреса:

```
https://rx.example.ru/Integration/odata/ISimpleDocuments?$select=Id,Name,Created&$expand=Author&$filter=Created ge 2024-01-01&$orderby=Created desc&$top=50
```

---

## Использование Core как библиотеки

`Core` не зависит от WPF и годится для скриптов, консольных утилит и интеграций.

```csharp
using DirectumODataConstructor.Core.Metadata;
using DirectumODataConstructor.Core.Query;
using DirectumODataConstructor.Core.Url;

ServiceAddress address = ServiceAddress.Parse("https://rx.example.ru/Integration/odata/$metadata");

var spec = new QuerySpec
{
    EntitySetName = "ISimpleDocuments",
    Mode = QueryMode.Collection,
    Top = 50,
};
spec.Select.Add("Id");
spec.Select.Add("Name");
spec.OrderBy.Add(new OrderByTerm("Created", descending: true));

// Модель метаданных нужна для валидации имён и типизации литералов
MetadataModel model = CsdlParser.Parse(csdlXmlText);
BuiltRequest request = UrlBuilder.Build(address, spec, model);

Console.WriteLine(request.DisplayUrl);   // читаемый вид
Console.WriteLine(request.Url);          // percent-encoded, готов к отправке
Console.WriteLine(request.Error);        // null, если запрос корректен
```

`ServiceAddress` намеренно требует, чтобы адрес оканчивался на `/$metadata`, — базовый адрес
сервиса вычисляется из него, без жёстко зашитого `/Integration/odata/`.

---

## Архитектура в двух словах

- **Core** — вся предметная логика: схема, литералы, сборка URL, HTTP, разбор ошибок. Покрыта тестами.
- **ViewModels** — состояние экрана и команды. Сетевой доступ идёт через `IODataGateway`,
  поэтому тесты подставляют `FakeGateway` и работают без сервера.
- **Core/Deployment** — развёртывание приложения самим собой: пути установки, разбор
  `--install` / `--uninstall`, копирование файлов, удаление. Ярлыки — через интерфейс `IShortcutWriter`,
  поэтому логика проверяется тестами без COM и без Windows.
- **Wpf** — только разметка и тонкий code-behind (выбор узла в `TreeView`, `PasswordBox`,
  буфер обмена). Бизнес-логики в окне нет.

Такое разделение позволяет менять UI (WPF → Avalonia → веб) без переписывания логики.

---

## Ограничения и известные особенности

- Только **GET**-запросы. Создание, изменение и удаление сущностей не поддерживаются — это
  сознательное сужение по ТЗ.
- Ярлыки `.lnk` создаются только в Windows и только если в системе зарегистрирован `WScript.Shell`
  (есть везде начиная с XP, но может быть запрещён политикой). Если COM недоступен, приложение
  всё равно разворачивается — установка не отменяется, замечание показывается в строке состояния.
- Только **Basic**-аутентификация. OAuth/OIDC и NTLM не реализованы.
- Учётные данные живут в памяти процесса и никуда не сохраняются; пароль нельзя записать в файл.
  При работе по `http://` Basic-заголовок передаётся фактически открытым текстом — используйте HTTPS.
- Состояние сессии между запусками не сохраняется.
- Очень большие ответы (сотни мегабайт) читаются целиком в память — для тяжёлых выгрузок
  применяйте `$top`/`$skip` или обращайтесь к сервису напрямую.
- Запуск возможен только на Windows; сборка — кроссплатформенная.

---

## Разработка

```bash
# сверка биндингов XAML со свойствами ViewModel (не требует Windows-рантайма)
dotnet run --project tools/BindingCheck
```

Утилита печатает JSON-карту публичных свойств ViewModel — по ней удобно проверять, что путь
в `{Binding ...}` существует, и ловить опечатки до запуска окна.

Чек-лист соответствия ТЗ — в [REQUIREMENTS.md](REQUIREMENTS.md).

---

## Лицензия

Внутренний проект. Условия распространения — по договорённости с владельцем кодовой базы.

---

## Контроль целостности

Эталонные значения для `release\DirectumODataConstructor.exe`
(идентичен `publish\win-x64\DirectumODataConstructor.exe`):

```
размер (байт) : 66440704
SHA-256       : f4b4bd9c1ce99090aa8c4059979215d5e74a409294437e141ea452d0bd1f8451
```

Проверка в Windows PowerShell:

```powershell
Get-FileHash .\DirectumODataConstructor.exe -Algorithm SHA256
(Get-Item .\DirectumODataConstructor.exe).Length
```

Если хеш или размер не совпали — файл скачан не полностью (обрыв связи,
антивирус, «экономия трафика» прокси). Скачайте архив заново, файл
распаковывайте целиком: exe не зависит от соседних файлов.
