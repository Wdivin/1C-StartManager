using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace StartManager.Core;

public sealed record ListSnapshot(string Path, DateTime Created, bool Auto, int BaseCount, string Comment, string Hash);

/// <summary>
/// Copies of the base list: ibases.v8i plus StartManager extras (logins, favorites, backup settings) of those bases,
/// packed into one zip in Data\ListBackups. Automatic copies are made whenever the list on disk changed.
/// </summary>
public static class ListBackup
{
    const string V8iEntry = "ibases.v8i";
    const string ExtrasEntry = "extras.json";
    const string InfoEntry = "info.json";

    sealed record Info(DateTime Created, bool Auto, int BaseCount, string Comment, string Hash);

    public static string Dir(AppSettings s) => Path.Combine(Path.GetDirectoryName(s.FilePath)!, "ListBackups");

    static string HashOf(byte[] data) => Convert.ToHexString(SHA256.HashData(data))[..16];

    static int CountBases(string text) => IniDocument.Parse(text).Sections.Count(s => s.Name.Length > 0 && !InfoBase.IsGroupSection(s));

    /// <summary>Creates a copy of the list file as it is on disk now.</summary>
    public static ListSnapshot Create(string v8iPath, AppSettings s, bool auto, string comment = "")
    {
        var data = File.Exists(v8iPath) ? File.ReadAllBytes(v8iPath) : Array.Empty<byte>();
        return CreateFrom(data, s, auto, comment);
    }

    static ListSnapshot CreateFrom(byte[] data, AppSettings s, bool auto, string comment)
    {
        var dir = Dir(s);
        Directory.CreateDirectory(dir);
        var text = Decode(data);
        var ids = IniDocument.Parse(text).Sections.Select(x => x.Get("ID")).Where(x => !string.IsNullOrEmpty(x)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var extras = s.Bases.Where(kv => ids.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        var now = DateTime.Now;
        var info = new Info(now, auto, CountBases(text), comment, HashOf(data));

        var name = $"list_{now:yyyy-MM-dd_HH-mm-ss}{(auto ? "_auto" : "")}.zip";
        var path = Path.Combine(dir, name);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)}_{i}.zip");

        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using (var e = zip.CreateEntry(V8iEntry).Open()) e.Write(data);
            using (var e = zip.CreateEntry(ExtrasEntry).Open()) JsonSerializer.Serialize(e, extras, AppSettings.JsonOptions);
            using (var e = zip.CreateEntry(InfoEntry).Open()) JsonSerializer.Serialize(e, info, AppSettings.JsonOptions);
        }
        return new ListSnapshot(path, now, auto, info.BaseCount, comment, info.Hash);
    }

    /// <summary>Makes an automatic copy if the list on disk differs from the newest copy. Returns the new copy or null.</summary>
    public static ListSnapshot? AutoSave(string v8iPath, AppSettings s)
    {
        if (!s.ListAutoSave || !File.Exists(v8iPath)) return null;
        var data = File.ReadAllBytes(v8iPath);
        var latest = List(s).FirstOrDefault();
        if (latest != null && latest.Hash == HashOf(data)) return null;
        var snap = CreateFrom(data, s, auto: true, comment: "");
        Prune(s);
        return snap;
    }

    /// <summary>Keeps the newest <see cref="AppSettings.ListAutoKeep"/> automatic copies; manual copies are never removed.</summary>
    public static void Prune(AppSettings s)
    {
        foreach (var old in List(s).Where(x => x.Auto).Skip(Math.Max(1, s.ListAutoKeep)))
            try { File.Delete(old.Path); } catch { }
    }

    public static List<ListSnapshot> List(AppSettings s)
    {
        var res = new List<ListSnapshot>();
        var dir = Dir(s);
        if (!Directory.Exists(dir)) return res;
        foreach (var f in Directory.EnumerateFiles(dir, "*.zip"))
        {
            try
            {
                using var zip = ZipFile.OpenRead(f);
                var e = zip.GetEntry(InfoEntry);
                if (e == null) continue;
                using var st = e.Open();
                var i = JsonSerializer.Deserialize<Info>(st, AppSettings.JsonOptions);
                if (i != null) res.Add(new ListSnapshot(f, i.Created, i.Auto, i.BaseCount, i.Comment, i.Hash));
            }
            catch { /* not ours or broken */ }
        }
        return res.OrderByDescending(x => x.Created).ToList();
    }

    public static (string V8iText, Dictionary<string, BaseExtras> Extras) Read(string snapshotPath)
    {
        using var zip = ZipFile.OpenRead(snapshotPath);
        var v = zip.GetEntry(V8iEntry) ?? throw new InvalidDataException("В архиве нет ibases.v8i");
        byte[] data;
        using (var st = v.Open()) using (var ms = new MemoryStream()) { st.CopyTo(ms); data = ms.ToArray(); }
        var extras = new Dictionary<string, BaseExtras>(StringComparer.OrdinalIgnoreCase);
        if (zip.GetEntry(ExtrasEntry) is { } x)
        {
            using var st = x.Open();
            var d = JsonSerializer.Deserialize<Dictionary<string, BaseExtras>>(st, AppSettings.JsonOptions);
            if (d != null) foreach (var kv in d) extras[kv.Key] = kv.Value;
        }
        return (Decode(data), extras);
    }

    /// <summary>Reads a copy (zip) or a plain .v8i file.</summary>
    public static (string V8iText, Dictionary<string, BaseExtras> Extras) ReadAny(string path)
    {
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return Read(path);
        return (Decode(File.ReadAllBytes(path)), new Dictionary<string, BaseExtras>(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Replace: the list becomes exactly the copy. Merge: bases from the copy that are missing (by ID, or by
    /// connection string when there is no ID) are appended. The current list is saved as an automatic copy first.
    /// Returns the number of bases written/added.
    /// </summary>
    public static int Restore(string v8iText, Dictionary<string, BaseExtras> extras, string v8iPath, AppSettings s, bool replace)
    {
        if (File.Exists(v8iPath))
            CreateFrom(File.ReadAllBytes(v8iPath), s, auto: true, comment: "Перед восстановлением списка");

        var src = IniDocument.Parse(v8iText);
        int count;
        IniDocument target;
        if (replace)
        {
            target = src;
            count = src.Sections.Count(x => x.Name.Length > 0 && !InfoBase.IsGroupSection(x));
        }
        else
        {
            target = File.Exists(v8iPath) ? IniDocument.Load(v8iPath) : new IniDocument();
            var ids = target.Sections.Select(x => x.Get("ID") ?? "").Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var connects = target.Sections.Where(x => !InfoBase.IsGroupSection(x)).Select(x => Norm(x.Get("Connect"))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var groups = target.Sections.Where(InfoBase.IsGroupSection).Select(InfoBase.GroupPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            count = 0;
            foreach (var sec in src.Sections.Where(x => x.Name.Length > 0))
            {
                var id = sec.Get("ID") ?? "";
                if (InfoBase.IsGroupSection(sec))
                {   // folders travel along but are not counted as bases
                    if (!ids.Contains(id) && groups.Add(InfoBase.GroupPath(sec))) target.Sections.Add(sec);
                    continue;
                }
                if (id.Length > 0 ? ids.Contains(id) : connects.Contains(Norm(sec.Get("Connect")))) continue;
                if (id.Length > 0 && connects.Contains(Norm(sec.Get("Connect")))) continue; // same base under another ID
                target.Sections.Add(sec);
                count++;
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(v8iPath)!);
        target.Save(v8iPath);

        var present = target.Sections.Select(x => x.Get("ID") ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in extras)
            if (present.Contains(kv.Key) && (replace || !s.Bases.ContainsKey(kv.Key)))
                s.Bases[kv.Key] = kv.Value;
        Prune(s);
        return count;
    }

    static string Norm(string? connect) => (connect ?? "").Replace(" ", "").TrimEnd(';').ToLowerInvariant();

    static string Decode(byte[] data)
    {
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        try { return new UTF8Encoding(false, true).GetString(data); }
        catch { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(1251).GetString(data); }
    }
}
