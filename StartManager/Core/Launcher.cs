using System.Diagnostics;
using System.Text;

namespace StartManager.Core;

public sealed class LaunchPlan
{
    public required string Exe { get; init; }
    public required string Arguments { get; init; }
    public required Platform Platform { get; init; }
    public bool RunAsAdmin { get; init; }

    /// <summary>Arguments with passwords masked, for display and logs.</summary>
    public required string SafeArguments { get; init; }
}

/// <summary>One-off changes for a single launch ("Запуск с параметрами").</summary>
public sealed record LaunchOverrides(string? ExtraArgs = null, string? Version = null, bool? RunAsAdmin = null, string? ExternalProcessing = null)
{
    /// <summary>Client for this launch only (Enterprise mode).</summary>
    public ClientKind? Client { get; init; }
    public ThickMode? ThickMode { get; init; }
    /// <summary>Log in as this user for this launch only (password in plain text, never stored).</summary>
    public string? User { get; init; }
    public string? Password { get; init; }
}

public static class Launcher
{
    /// <summary>Settings switch "режим обычного приложения": when off, ordinary mode is hidden everywhere and never forced.</summary>
    public static bool AllowOrdinary { get; set; } = true;

    /// <summary>Builds the command line. Throws <see cref="LaunchException"/> with a user-facing message.</summary>
    public static LaunchPlan Build(InfoBase b, BaseExtras x, LaunchMode mode, IReadOnlyList<Platform> platforms, LaunchOverrides? o = null)
    {
        if (string.IsNullOrWhiteSpace(b.Connect)) throw new LaunchException("У базы не задана строка подключения.");
        if (mode == LaunchMode.Designer && b.IsWeb)
            throw new LaunchException("Конфигуратор нельзя открыть для web-базы.");

        var client = mode == LaunchMode.Designer ? ClientKind.Thick : o?.Client ?? b.Client;
        bool needThick = client == ClientKind.Thick;
        var version = o?.Version ?? b.Version;

        if (client == ClientKind.Web)
        {
            // Web client = the published base opened in the browser.
            if (!b.IsWeb || string.IsNullOrWhiteSpace(b.ConnectParam("ws")))
                throw new LaunchException("Веб-клиент доступен только для баз, опубликованных на веб-сервере (подключение ws=…).");
            var url = b.ConnectParam("ws")!.Trim();
            return new LaunchPlan
            {
                Exe = url, Arguments = "", SafeArguments = "",
                Platform = PlatformRegistry.Resolve(platforms, version, x.Arch, false) ?? platforms.FirstOrDefault()
                           ?? new Platform { Version = new Version(0, 0), BinDir = "", Arch = Arch.X64 },
            };
        }
        string exe;
        Platform? platform;
        if (o?.Version == null && !string.IsNullOrWhiteSpace(x.ExePath))
        {
            // Explicit executable chosen in the base properties.
            exe = x.ExePath.Trim().Trim('"');
            if (!File.Exists(exe)) throw new LaunchException($"Не найден исполняемый файл:\n{exe}");
            var dir = Path.GetDirectoryName(exe)!;
            platform = platforms.FirstOrDefault(p => string.Equals(p.BinDir.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                       ?? Platform.FromExe(exe);
            if (needThick && Path.GetFileName(exe).Equals("1cv8c.exe", StringComparison.OrdinalIgnoreCase))
            {
                if (!platform.HasThick) throw new LaunchException(mode == LaunchMode.Designer
                    ? "Для Конфигуратора нужен 1cv8.exe, а указан тонкий клиент 1cv8c.exe."
                    : "Для толстого клиента нужен 1cv8.exe, а указан тонкий клиент 1cv8c.exe.");
                exe = platform.ThickExe;
            }
            else if (client == ClientKind.Thin && platform.HasThin) exe = platform.ThinExe;
        }
        else
        {
            platform = PlatformRegistry.Resolve(platforms, version, x.Arch, needThick);
            // No explicit version: honor DefaultVersion that 1C remembers for the base (important for
            // server bases — the client must match the cluster version), if that platform is installed.
            if (string.IsNullOrWhiteSpace(version) && b.Section.Get("DefaultVersion") is { Length: > 0 } dv)
                platform = PlatformRegistry.Resolve(platforms.Where(p => PlatformRegistry.MatchesMask(p.Version, dv)).ToList(), dv, x.Arch, needThick) ?? platform;
            if (platform == null)
            {
                var installed = platforms.Count == 0 ? "не найдено ни одной" : string.Join(", ", platforms.Select(p => p.ToString()));
                throw new LaunchException(
                    $"Не найдена платформа 1С для версии «{(string.IsNullOrEmpty(version) ? "любая" : version)}»" +
                    (needThick ? " с толстым клиентом/конфигуратором (1cv8.exe)" : "") +
                    $".\nУстановлены: {installed}.");
            }

            if (needThick) exe = platform.ThickExe;
            else if (client == ClientKind.Thin || b.IsWeb) exe = platform.HasThin ? platform.ThinExe : platform.ThickExe;
            else exe = platform.HasThick ? platform.ThickExe : platform.ThinExe; // Auto: 1cv8.exe decides itself
        }

        var args = new StringBuilder();
        var safe = new StringBuilder();
        void Add(string s, string? masked = null)
        {
            args.Append(' ').Append(s);
            safe.Append(' ').Append(masked ?? s);
        }
        static string Q(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";

        Add(mode == LaunchMode.Designer ? "DESIGNER" : "ENTERPRISE");
        Add("/IBConnectionString " + Q(b.Connect));
        if (mode == LaunchMode.Enterprise && client == ClientKind.Thick)
        {
            var tm = o?.ThickMode ?? x.ThickMode;
            if (tm == ThickMode.Ordinary && AllowOrdinary) Add("/RunModeOrdinaryApplication");
            else if (tm == ThickMode.Managed) Add("/RunModeManagedApplication");
        }

        bool useLogin = mode == LaunchMode.Designer ? x.UseDesignerLogin : x.UseEnterpriseLogin;
        var user = mode == LaunchMode.Designer ? x.DesignerUser : x.EnterpriseUser;
        var pwd = Secret.Unprotect(mode == LaunchMode.Designer ? x.DesignerPassword : x.EnterprisePassword);

        if (o?.User != null)
        {
            // One-off login ("Запустить с авторизацией")
            Add("/WA-");
            Add("/N " + Q(o.User));
            if (!string.IsNullOrEmpty(o.Password)) Add("/P " + Q(o.Password), "/P \"***\"");
        }
        else if (x.OsAuthentication) Add("/WA+");
        else if (useLogin && !string.IsNullOrEmpty(user))
        {
            Add("/WA-");
            Add("/N " + Q(user));
            if (!string.IsNullOrEmpty(pwd)) Add("/P " + Q(pwd), "/P \"***\"");
        }

        if (mode == LaunchMode.Designer && x.UseStorage && !string.IsNullOrWhiteSpace(x.StorageDir))
        {
            Add("/ConfigurationRepositoryF " + Q(x.StorageDir));
            if (!string.IsNullOrEmpty(x.StorageUser)) Add("/ConfigurationRepositoryN " + Q(x.StorageUser));
            var sp = Secret.Unprotect(x.StoragePassword);
            if (!string.IsNullOrEmpty(sp)) Add("/ConfigurationRepositoryP " + Q(sp), "/ConfigurationRepositoryP \"***\"");
        }

        var epf = o?.ExternalProcessing ?? x.ExternalProcessing;
        if (mode == LaunchMode.Enterprise && !string.IsNullOrWhiteSpace(epf)) Add("/Execute " + Q(epf.Trim().Trim('"')));

        var extra = o?.ExtraArgs ?? x.ExtraArgs;
        if (!string.IsNullOrWhiteSpace(extra)) Add(extra.Trim(), MaskPasswords(extra.Trim()));

        return new LaunchPlan
        {
            Exe = exe,
            Arguments = args.ToString().TrimStart(),
            SafeArguments = safe.ToString().TrimStart(),
            Platform = platform,
            RunAsAdmin = o?.RunAsAdmin ?? x.RunAsAdmin,
        };
    }

    static readonly System.Text.RegularExpressions.Regex PwdKey = new(
        @"(/P|/ConfigurationRepositoryP)(\s+)(""(?:[^""]|"""")*""|\S+)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Hides values of /P and /ConfigurationRepositoryP typed into extra parameters.</summary>
    public static string MaskPasswords(string s) => PwdKey.Replace(s, m => m.Groups[1].Value + m.Groups[2].Value + "\"***\"");

    public static void Start(LaunchPlan plan)
    {
        var psi = new ProcessStartInfo(plan.Exe, plan.Arguments)
        {
            UseShellExecute = true,
            WorkingDirectory = File.Exists(plan.Exe) ? Path.GetDirectoryName(plan.Exe)! : "",
        };
        if (plan.RunAsAdmin) psi.Verb = "runas";
        Process.Start(psi);
    }
}

public sealed class LaunchException(string message) : Exception(message);
