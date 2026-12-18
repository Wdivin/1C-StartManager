using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StartManager.Core;

/// <summary>StartManager-only data for one infobase, keyed by the base ID from ibases.v8i.</summary>
public sealed class BaseExtras
{
    public Arch Arch { get; set; } = Arch.Auto;
    public bool RunAsAdmin { get; set; }
    public ThickMode ThickMode { get; set; } = ThickMode.Default;
    public bool OsAuthentication { get; set; }

    public bool UseEnterpriseLogin { get; set; }
    public string EnterpriseUser { get; set; } = "";
    public string EnterprisePassword { get; set; } = ""; // DPAPI-protected, base64

    public bool UseDesignerLogin { get; set; }
    public string DesignerUser { get; set; } = "";
    public string DesignerPassword { get; set; } = "";

    public bool UseStorage { get; set; }
    public string StorageDir { get; set; } = "";
    public string StorageUser { get; set; } = "";
    public string StoragePassword { get; set; } = "";

    /// <summary>Extra command line keys added to every launch (e.g. /UC, /C, /DisableStartupMessages).</summary>
    public string ExtraArgs { get; set; } = "";
    public LaunchMode DoubleClick { get; set; } = LaunchMode.Enterprise;
    public bool Favorite { get; set; }
    public string Note { get; set; } = "";
    public DateTime? LastLaunch { get; set; }

    /// <summary>Backup folder for this base (used by scripts whose target is empty).</summary>
    public string BackupFolder { get; set; } = "";
    /// <summary>{Prefix} in backup file names.</summary>
    public string BackupPrefix { get; set; } = "";
    /// <summary>Default backup script for this base.</summary>
    public string BackupScriptId { get; set; } = "";

    /// <summary>Set by legacy import when the old program had a password we could not decode.</summary>
    public bool PasswordNeedsReentry { get; set; }

    /// <summary>Explicit 1cv8.exe / 1cv8c.exe instead of choosing a platform by version.</summary>
    public string ExePath { get; set; } = "";
    /// <summary>External data processor opened on start of 1C:Enterprise (/Execute).</summary>
    public string ExternalProcessing { get; set; } = "";
    /// <summary>Protects the base from accidental removal from the list.</summary>
    public bool NoDelete { get; set; }
}

/// <summary>A command line key for the parameters builder (user-defined ones are stored in settings).</summary>
public sealed class LaunchParamDef
{
    public string Key { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Hint for the value ("код", "путь к файлу"), empty when the key takes no value.</summary>
    public string Value { get; set; } = "";
    /// <summary>"E" — 1C:Enterprise, "D" — Designer, "" — both.</summary>
    public string Mode { get; set; } = "";
    public override string ToString() => Key;
}

public sealed class AppSettings
{
    public Dictionary<string, BaseExtras> Bases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> ExtraPlatformRoots { get; set; } = new();
    /// <summary>Platforms added by hand: paths to 1cv8.exe / 1cv8c.exe (may be unregistered in the system).</summary>
    public List<string> ManualPlatforms { get; set; } = new();
    /// <summary>Default build per line, e.g. "8.5" → "8.5.1.1150": used for bases asking for "8.5" or for no version.</summary>
    public Dictionary<string, string> PlatformDefaults { get; set; } = new();
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool HideOnLaunch { get; set; }
    /// <summary>After launching a base: minimize the window to the taskbar (when HideOnLaunch is off).</summary>
    public bool MinimizeOnLaunch { get; set; }
    public bool TrayOnMinimize { get; set; }
    public bool TrayOnEsc { get; set; } = true;
    /// <summary>Show and use the thick client "ordinary application" mode (old 8.x configurations).</summary>
    public bool UseOrdinaryApp { get; set; } = true;
    public bool ShowRecent { get; set; } = true;
    public int RecentCount { get; set; } = 7;
    public bool LegacyImportDone { get; set; }
    public List<BackupScript> BackupScripts { get; set; } = BackupScript.Defaults();
    /// <summary>Used when neither the script nor the base has a backup folder.</summary>
    public string DefaultBackupFolder { get; set; } = "";
    public List<string> ScanFolders { get; set; } = new();
    /// <summary>Automatic copies of ibases.v8i whenever it changes.</summary>
    public bool ListAutoSave { get; set; } = true;
    public int ListAutoKeep { get; set; } = 50;
    /// <summary>User's own keys for the launch parameters builder.</summary>
    public List<LaunchParamDef> CustomParams { get; set; } = new();
    public int[]? WindowBounds { get; set; }
    /// <summary>Check GitHub releases (through gh) on start.</summary>
    public bool CheckUpdates { get; set; } = true;
    public DateTime? LastUpdateCheck { get; set; }

    [JsonIgnore] public string FilePath { get; private set; } = "";

    public BaseExtras For(string id)
    {
        if (string.IsNullOrEmpty(id)) return new BaseExtras();
        if (!Bases.TryGetValue(id, out var e)) Bases[id] = e = new BaseExtras();
        return e;
    }

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Portable by default: Data\settings.json next to the exe; falls back to %APPDATA% if not writable.</summary>
    public static string DefaultPath()
    {
        var portable = Path.Combine(AppContext.BaseDirectory, "Data");
        try
        {
            Directory.CreateDirectory(portable);
            var probe = Path.Combine(portable, ".write");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return Path.Combine(portable, "settings.json");
        }
        catch
        {
            var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "1C-StartManager");
            Directory.CreateDirectory(roaming);
            return Path.Combine(roaming, "settings.json");
        }
    }

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath();
        AppSettings s;
        try
        {
            s = File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new() : new();
        }
        catch { s = new AppSettings(); File.Copy(path, path + ".broken", true); }
        s.Bases = new Dictionary<string, BaseExtras>(s.Bases, StringComparer.OrdinalIgnoreCase);
        s.FilePath = path;
        return s;
    }

    public void Save()
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
    }
}

/// <summary>Password protection with Windows DPAPI (bound to the current Windows user).</summary>
public static class Secret
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var data = Encoding.UTF8.GetBytes(plain);
        return "dpapi:" + Convert.ToBase64String(Crypt(data, protect: true));
    }

    public static string Unprotect(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        if (!stored.StartsWith("dpapi:")) return stored;
        try { return Encoding.UTF8.GetString(Crypt(Convert.FromBase64String(stored[6..]), protect: false)); }
        catch { return ""; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DataBlob { public int cbData; public IntPtr pbData; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptProtectData(ref DataBlob pDataIn, string? szDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr hMem);

    static byte[] Crypt(byte[] input, bool protect)
    {
        var inBlob = new DataBlob { cbData = input.Length, pbData = Marshal.AllocHGlobal(input.Length) };
        var outBlob = new DataBlob();
        try
        {
            Marshal.Copy(input, 0, inBlob.pbData, input.Length);
            const int UiForbidden = 0x1;
            bool ok = protect
                ? CryptProtectData(ref inBlob, "1C-StartManager", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref outBlob);
            if (!ok) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            var result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }
}
