namespace StartManager.Core;

public sealed record FoundBase(string Folder, string SuggestedName, long Size, DateTime Modified);

/// <summary>Finds file infobases (folders with 1Cv8.1CD) that are not in the list yet.</summary>
public static class BaseScanner
{
    static readonly string[] SkipDirs =
    {
        "Windows", "$Recycle.Bin", "System Volume Information", "ProgramData\\Microsoft",
        "node_modules", ".git", "WinSxS",
    };

    public static List<FoundBase> Scan(IEnumerable<string> roots, IEnumerable<InfoBase> registered,
        Action<string>? progress, CancellationToken ct)
    {
        var known = new HashSet<string>(registered.Where(b => b.IsFile)
            .Select(b => Normalize(b.ConnectParam("File") ?? "")), StringComparer.OrdinalIgnoreCase);
        var found = new List<FoundBase>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots.Where(Directory.Exists))
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var dir = stack.Pop();
                progress?.Invoke(dir);
                try
                {
                    var cd = Path.Combine(dir, "1Cv8.1CD");
                    if (File.Exists(cd))
                    {
                        var n = Normalize(dir);
                        if (!known.Contains(n) && seen.Add(n))
                        {
                            var fi = new FileInfo(cd);
                            found.Add(new FoundBase(dir, SuggestName(dir), fi.Length, fi.LastWriteTime));
                        }
                        continue; // a base folder does not contain other bases
                    }
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                    {
                        var attrs = File.GetAttributes(sub);
                        if ((attrs & FileAttributes.ReparsePoint) != 0) continue; // junctions/symlinks — avoid loops
                        if (SkipDirs.Any(s => sub.EndsWith("\\" + s, StringComparison.OrdinalIgnoreCase))) continue;
                        stack.Push(sub);
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
        }
        return found.OrderBy(f => f.Folder, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Name from the folder: generic names like "Base"/"FileBase"/"1C" take the parent folder name.</summary>
    public static string SuggestName(string dir)
    {
        var generic = new[] { "base", "filebase", "db", "data", "1c", "1cv8", "ib", "infobase", "база" };
        var d = new DirectoryInfo(dir);
        var name = d.Name;
        if (generic.Contains(name.ToLowerInvariant()) && d.Parent != null) name = d.Parent.Name + " - " + name;
        return name;
    }

    public static string Normalize(string path)
    {
        try { return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\'); }
        catch { return path.Trim().TrimEnd('\\'); }
    }

    /// <summary>File bases in the list whose 1Cv8.1CD is missing.</summary>
    public static bool IsMissing(InfoBase b)
    {
        if (!b.IsFile) return false;
        var dir = b.ConnectParam("File");
        if (string.IsNullOrEmpty(dir)) return true;
        if (dir.StartsWith(@"\\")) return false; // network share — don't block UI on unreachable hosts
        try { return !File.Exists(Path.Combine(dir, "1Cv8.1CD")); } catch { return false; }
    }
}
