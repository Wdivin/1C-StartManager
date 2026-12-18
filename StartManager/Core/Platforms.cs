using System.Text.RegularExpressions;

namespace StartManager.Core;

public enum Arch { Auto, X64, X86 }

/// <summary>An installed 1C:Enterprise platform (one versioned folder with bin\1cv8*.exe).</summary>
public sealed class Platform
{
    public required Version Version { get; init; }
    public required string BinDir { get; init; }
    public required Arch Arch { get; init; }
    /// <summary>Added by hand in the platforms window (not found by scanning).</summary>
    public bool Manual { get; init; }
    public string Line => $"{Version.Major}.{Version.Minor}";

    public string ThickExe => Path.Combine(BinDir, "1cv8.exe");
    public string ThinExe => Path.Combine(BinDir, "1cv8c.exe");
    public bool HasThick => File.Exists(ThickExe);
    public bool HasThin => File.Exists(ThinExe);

    public override string ToString() => $"{Version} ({(Arch == Arch.X86 ? "x86" : "x64")})";

    /// <summary>Platform for an arbitrary 1cv8*.exe (version from the file, or from its folder name).</summary>
    public static Platform FromExe(string exe)
    {
        var dir = Path.GetDirectoryName(exe)!;
        var fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
        Version? v = null;
        if (fv.FileMajorPart > 0) v = new Version(fv.FileMajorPart, fv.FileMinorPart, fv.FileBuildPart, fv.FilePrivatePart);
        else Version.TryParse(Path.GetFileName(Path.GetDirectoryName(dir)) ?? "", out v);
        return new Platform { Version = v ?? new Version(0, 0, 0, 0), BinDir = dir, Arch = PlatformRegistry.PeArch(exe), Manual = true };
    }
}

/// <summary>
/// Finds installed platforms of any version (8.2, 8.3, 8.5 and newer) by scanning the
/// install roots instead of relying on a hardcoded list of major versions.
/// </summary>
public static class PlatformRegistry
{
    static readonly Regex VersionDir = new(@"^\d+\.\d+\.\d+\.\d+$", RegexOptions.Compiled);

    /// <summary>Per-line default builds ("8.5" → "8.5.1.1150"), from settings. Applied by <see cref="Resolve"/>.</summary>
    public static Dictionary<string, string> LineDefaults { get; set; } = new();

    /// <summary>Everything the settings know about: scanned platforms + hand-added executables; also applies line defaults.</summary>
    public static List<Platform> Discover(AppSettings s)
    {
        LineDefaults = new Dictionary<string, string>(s.PlatformDefaults);
        var list = Discover(s.ExtraPlatformRoots);
        foreach (var exe in s.ManualPlatforms)
        {
            try
            {
                if (!File.Exists(exe)) continue;
                var p = Platform.FromExe(exe);
                if (list.Any(x => string.Equals(x.BinDir.TrimEnd('\\'), p.BinDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(p);
            }
            catch { }
        }
        return list.OrderByDescending(p => p.Version).ThenBy(p => p.Arch).ToList();
    }

    public static List<Platform> Discover(IEnumerable<string>? extraRoots = null)
    {
        var roots = new List<string>();
        void Add(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            p = Environment.ExpandEnvironmentVariables(p.Trim().Trim('"'));
            if (Directory.Exists(p) && !roots.Any(r => string.Equals(Path.GetFullPath(r), Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase)))
                roots.Add(p);
        }

        // Install locations registered by 1C installer in 1CEStart.cfg
        foreach (var cfg in OneCPaths.StartCfgFiles())
        {
            try
            {
                foreach (var s in IniDocument.Load(cfg).Sections)
                    foreach (var e in s.Entries)
                        if (e.Value != null && e.Key.Equals("InstalledLocation", StringComparison.OrdinalIgnoreCase))
                            Add(e.Value);
            }
            catch { /* unreadable cfg — ignore */ }
        }

        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "1cv8"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "1cv8"));
        Add(@"C:\Program Files\1cv8");
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "1cv8"));
        Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "1cv8_x86"));
        if (extraRoots != null) foreach (var r in extraRoots) Add(r);

        var result = new List<Platform>();
        foreach (var root in roots)
        {
            IEnumerable<string> dirs;
            try { dirs = Directory.EnumerateDirectories(root); } catch { continue; }
            foreach (var dir in dirs)
            {
                var name = Path.GetFileName(dir);
                if (!VersionDir.IsMatch(name)) continue;
                var bin = Path.Combine(dir, "bin");
                var exe = File.Exists(Path.Combine(bin, "1cv8.exe")) ? Path.Combine(bin, "1cv8.exe")
                        : File.Exists(Path.Combine(bin, "1cv8c.exe")) ? Path.Combine(bin, "1cv8c.exe") : null;
                if (exe == null) continue;
                var p = new Platform { Version = Version.Parse(name), BinDir = bin, Arch = PeArch(exe) };
                if (!result.Any(x => x.Version == p.Version && x.Arch == p.Arch)) result.Add(p);
            }
        }
        return result.OrderByDescending(p => p.Version).ThenBy(p => p.Arch).ToList();
    }

    /// <summary>Reads the PE header machine type: 0x8664 = x64, 0x14c = x86.</summary>
    internal static Arch PeArch(string exe)
    {
        try
        {
            using var fs = File.OpenRead(exe);
            using var br = new BinaryReader(fs);
            fs.Position = 0x3C;
            int peOffset = br.ReadInt32();
            fs.Position = peOffset + 4;
            ushort machine = br.ReadUInt16();
            return machine == 0x14c ? Arch.X86 : Arch.X64;
        }
        catch { return Arch.X64; }
    }

    /// <summary>True when version matches a 1C version mask: "8.5" matches 8.5.x.y, "8.3.24" matches 8.3.24.x.</summary>
    public static bool MatchesMask(Version v, string? mask)
    {
        if (string.IsNullOrWhiteSpace(mask)) return true;
        var parts = mask.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries);
        int[] vp = { v.Major, v.Minor, v.Build, v.Revision };
        for (int i = 0; i < parts.Length && i < 4; i++)
        {
            if (!int.TryParse(parts[i], out var n) || vp[i] != n) return false;
        }
        return true;
    }

    /// <summary>
    /// Picks the platform for a launch: newest version matching the mask, preferring the requested
    /// architecture (Auto prefers x64). Returns null if nothing matches the mask.
    /// </summary>
    public static Platform? Resolve(IReadOnlyList<Platform> all, string? mask, Arch arch, bool needThick)
    {
        var best = Newest(all, mask, arch, needThick);
        if (best == null) return null;
        // A mask no finer than a line ("8.5", "8" or none) uses the default build chosen for that line, if set and installed.
        int depth = string.IsNullOrWhiteSpace(mask) ? 0 : mask.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries).Length;
        if (depth <= 2 && LineDefaults.TryGetValue(best.Line, out var dv) && !string.IsNullOrWhiteSpace(dv))
            return Newest(all, dv, arch, needThick) ?? best;
        return best;
    }

    static Platform? Newest(IReadOnlyList<Platform> all, string? mask, Arch arch, bool needThick)
    {
        var candidates = all.Where(p => MatchesMask(p.Version, mask) && (!needThick || p.HasThick)).ToList();
        if (candidates.Count == 0) return null;
        var wanted = arch == Arch.X86 ? Arch.X86 : Arch.X64;
        return candidates.Where(p => p.Arch == wanted).OrderByDescending(p => p.Version).FirstOrDefault()
               ?? candidates.OrderByDescending(p => p.Version).First();
    }
}

public static class OneCPaths
{
    public static string RoamingStartDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "1C", "1CEStart");

    public static string UserIbasesFile => Path.Combine(RoamingStartDir, "ibases.v8i");

    public static IEnumerable<string> StartCfgFiles()
    {
        var a = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "1C", "1CEStart", "1CEStart.cfg");
        var b = Path.Combine(RoamingStartDir, "1CEStart.cfg");
        if (File.Exists(a)) yield return a;
        if (File.Exists(b)) yield return b;
    }

    /// <summary>Shared base lists from CommonInfoBases= entries of 1CEStart.cfg (read-only for us).</summary>
    public static List<string> CommonInfoBaseFiles()
    {
        var list = new List<string>();
        foreach (var cfg in StartCfgFiles())
        {
            try
            {
                foreach (var s in IniDocument.Load(cfg).Sections)
                    foreach (var e in s.Entries)
                        if (e.Value != null && e.Key.Equals("CommonInfoBases", StringComparison.OrdinalIgnoreCase))
                        {
                            var p = Environment.ExpandEnvironmentVariables(e.Value.Trim().Trim('"'));
                            if (File.Exists(p) && !list.Contains(p, StringComparer.OrdinalIgnoreCase)) list.Add(p);
                        }
            }
            catch { }
        }
        return list;
    }
}
