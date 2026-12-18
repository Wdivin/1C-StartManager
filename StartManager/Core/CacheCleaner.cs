using System.Diagnostics;

namespace StartManager.Core;

/// <summary>
/// 1C keeps per-base folders named by the base ID:
///   %LOCALAPPDATA%\1C\1cv8\{ID}  — program cache (configuration cache, client-server call cache);
///   %APPDATA%\1C\1cv8\{ID}       — user cache (user settings saved on the client, temporary data).
/// Clearing them is the classic cure for "strange" 1C behavior after updates.
/// </summary>
public static class CacheCleaner
{
    public sealed record CacheDir(string Path, string BaseId, bool IsUserCache, string Profile, long Size);

    public sealed record Result(int Deleted, int Failed, long Freed, List<string> Errors);

    /// <summary>Profile folders to scan: current user only, or all users (needs admin rights for others).</summary>
    public static List<(string Name, string Local, string Roaming)> Profiles(bool allUsers)
    {
        var res = new List<(string, string, string)>();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        res.Add((Environment.UserName, local, roaming));
        if (!allUsers) return res;

        var usersRoot = Directory.GetParent(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))?.FullName;
        if (usersRoot == null) return res;
        var mine = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            foreach (var p in Directory.EnumerateDirectories(usersRoot))
            {
                if (string.Equals(p, mine, StringComparison.OrdinalIgnoreCase)) continue;
                var name = Path.GetFileName(p);
                if (name is "Public" or "Default" or "Default User" or "All Users") continue;
                res.Add((name, Path.Combine(p, "AppData", "Local"), Path.Combine(p, "AppData", "Roaming")));
            }
        }
        catch { }
        return res;
    }

    /// <summary>All 1C cache folders (named by GUID) in the given profiles.</summary>
    public static List<CacheDir> Find(bool allUsers, bool withSize)
    {
        var res = new List<CacheDir>();
        foreach (var (name, local, roaming) in Profiles(allUsers))
        {
            foreach (var (root, isUser) in new[] { (Path.Combine(local, "1C", "1cv8"), false), (Path.Combine(roaming, "1C", "1cv8"), true) })
            {
                IEnumerable<string> dirs;
                try { dirs = Directory.EnumerateDirectories(root).ToList(); } catch { continue; }
                foreach (var d in dirs)
                {
                    var id = Path.GetFileName(d);
                    if (!Guid.TryParse(id, out _)) continue;
                    res.Add(new CacheDir(d, id, isUser, name, withSize ? DirSize(d) : 0));
                }
            }
        }
        return res;
    }

    public static Result Delete(IEnumerable<CacheDir> dirs)
    {
        int ok = 0, fail = 0;
        long freed = 0;
        var errors = new List<string>();
        foreach (var d in dirs)
        {
            try
            {
                var size = d.Size > 0 ? d.Size : DirSize(d.Path);
                Directory.Delete(d.Path, true);
                ok++;
                freed += size;
            }
            catch (Exception ex)
            {
                fail++;
                errors.Add($"{d.Path}: {ex.Message}");
            }
        }
        return new Result(ok, fail, freed, errors);
    }

    /// <summary>Running 1C client processes — their caches are locked and the base may misbehave if cleared.</summary>
    public static int Running1CProcesses()
    {
        int n = 0;
        foreach (var name in new[] { "1cv8", "1cv8c", "1cv8s" })
        {
            try { n += Process.GetProcessesByName(name).Length; } catch { }
        }
        return n;
    }

    public static long DirSize(string dir)
    {
        long size = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                try { size += new FileInfo(f).Length; } catch { }
        }
        catch { }
        return size;
    }
}
