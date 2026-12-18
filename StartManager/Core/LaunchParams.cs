using System.Text;

namespace StartManager.Core;

/// <summary>Catalog of 1cv8 command line keys for the parameters builder.</summary>
public static class LaunchParams
{
    static LaunchParamDef P(string key, string desc, string value = "", string mode = "") =>
        new() { Key = key, Description = desc, Value = value, Mode = mode };

    public static readonly IReadOnlyList<LaunchParamDef> BuiltIn = new[]
    {
        P("/UC", "Код разрешения начала сеанса (обход блокировки сеансов)", "код"),
        P("/C", "Параметр запуска, доступен в конфигурации через ПараметрЗапуска", "строка", "E"),
        P("/Execute", "Открыть внешнюю обработку сразу после запуска", "путь к файлу .epf", "E"),
        P("/URL", "Перейти по навигационной ссылке после запуска", "e1cib/…", "E"),
        P("/DisableStartupMessages", "Не показывать стартовые сообщения (о версии конфигурации и т.п.)"),
        P("/DisableStartupDialogs", "Не показывать стартовые диалоги (выбор базы, ввод пароля)"),
        P("/DisableSplash", "Не показывать заставку при запуске"),
        P("/ClearCache", "Очистить кеш клиент-серверных вызовов (тонкий и веб-клиент)", "", "E"),
        P("/AllowExecuteScheduledJobs -Off", "Не выполнять регламентные задания (файловая база)", "", "E"),
        P("/AllowExecuteScheduledJobs -Force", "Выполнять регламентные задания в этом сеансе (файловая база)", "", "E"),
        P("/RunModeOrdinaryApplication", "Обычное приложение (толстый клиент, старые формы)", "", "E"),
        P("/RunModeManagedApplication", "Управляемое приложение", "", "E"),
        P("/DisplayAllFunctions", "Показывать команду «Все функции»", "", "E"),
        P("/UsePrivilegedMode", "Сеанс в привилегированном режиме (нужны права администратора)", "", "E"),
        P("/LogUI", "Журнал действий пользователя (для сценарного тестирования)", "", "E"),
        P("/TESTMANAGER", "Запуск в режиме менеджера тестирования", "", "E"),
        P("/TESTCLIENT", "Запуск в режиме клиента тестирования", "", "E"),
        P("/TESTCLIENT -TPort", "Клиент тестирования на заданном порту", "порт", "E"),
        P("/Debug", "Включить отладку (сеанс подключается к отладчику)"),
        P("/Debug -http", "Отладка по протоколу HTTP"),
        P("/DebuggerURL", "Адрес сервера отладки", "http://host:1550"),
        P("/SimulateServerCallDelay", "Эмуляция задержки вызовов сервера (мс)", "-Call 100 -Send 10 -Receive 10", "E"),
        P("/EnableCheckModal", "Ошибка при вызове модальных методов (проверка режима модальности)", "", "E"),
        P("/EnableCheckServerCalls", "Ошибка при синхронных вызовах сервера", "", "E"),
        P("/O", "Скорость соединения: Normal или Low", "Low", "E"),
        P("/L", "Язык интерфейса платформы", "ru"),
        P("/VL", "Код локализации сеанса (формат дат и чисел)", "ru"),
        P("/Z", "Значения разделителей при запуске", "-,+Разделитель"),
        P("/UseHwLicenses+", "Искать локальный ключ защиты"),
        P("/UseHwLicenses-", "Не искать локальный ключ защиты"),
        P("/AppAutoCheckVersion+", "Автоматически подбирать версию платформы для базы"),
        P("/AppAutoCheckVersion-", "Не подбирать версию платформы автоматически"),
        P("/AppAutoCheckMode+", "Автоматически выбирать тонкий/толстый клиент"),
        P("/AppAutoCheckMode-", "Не выбирать режим клиента автоматически"),
        P("/DisableUnsafeActionProtection", "Отключить защиту от опасных действий для баз по маске", "маска строки подключения"),
        P("/SAOnRestart", "Запрашивать пароль при перезапуске сеанса", "", "E"),
        P("/OIDA-", "Не использовать OpenID-аутентификацию"),
        P("/Authoff", "Выполнить выход из OpenID-аутентификации"),
        P("/Out", "Файл для служебных сообщений", "путь к файлу"),
        P("/DumpResult", "Файл для кода результата пакетной команды", "путь к файлу", "D"),
        P("/ConfigurationRepositoryF", "Каталог или адрес хранилища конфигурации", "путь", "D"),
        P("/ConfigurationRepositoryN", "Пользователь хранилища", "имя", "D"),
        P("/ConfigurationRepositoryP", "Пароль пользователя хранилища", "пароль", "D"),
    };

    /// <summary>Appends a key (with a value if given) to a parameter string; values with spaces are quoted.</summary>
    public static string Append(string current, string key, string? value)
    {
        var sb = new StringBuilder(current.TrimEnd());
        if (sb.Length > 0) sb.Append(' ');
        sb.Append(key);
        if (!string.IsNullOrEmpty(value))
        {
            sb.Append(' ');
            sb.Append(NeedsQuotes(value) ? "\"" + value.Replace("\"", "\"\"") + "\"" : value);
        }
        return sb.ToString();
    }

    static bool NeedsQuotes(string v) =>
        !(v.StartsWith('"') && v.EndsWith('"')) && !v.StartsWith('-') && (v.Contains(' ') || v.Contains(';') || v.Contains('"'));

    /// <summary>Splits a parameter string into "/Key value…" groups, respecting quotes.</summary>
    public static List<string> Split(string s)
    {
        var tokens = new List<string>();
        var cur = new StringBuilder();
        bool q = false;
        foreach (var c in s)
        {
            if (c == '"') q = !q;
            if (!q && char.IsWhiteSpace(c)) { if (cur.Length > 0) { tokens.Add(cur.ToString()); cur.Clear(); } continue; }
            cur.Append(c);
        }
        if (cur.Length > 0) tokens.Add(cur.ToString());

        var groups = new List<string>();
        foreach (var t in tokens)
        {
            if (t.StartsWith('/') || groups.Count == 0) groups.Add(t);
            else groups[^1] += " " + t;
        }
        return groups;
    }
}
