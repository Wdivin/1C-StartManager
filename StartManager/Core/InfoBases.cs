namespace StartManager.Core;

public enum ClientKind { Auto, Thin, Thick, Web }

/// <summary>Thick client run mode: as the configuration decides, managed (УП) or ordinary (ОП) application.</summary>
public enum ThickMode { Default, Managed, Ordinary }
public enum LaunchMode { Enterprise, Designer }

/// <summary>
/// An infobase: core fields live in 1C's own ibases.v8i (so 1C's launcher stays in sync),
/// StartManager-specific extras (logins, storage, arch, favorites...) live in our settings.
/// </summary>
public sealed class InfoBase
{
    public InfoBase(IniSection section, string sourceFile, bool readOnly)
    {
        Section = section;
        SourceFile = sourceFile;
        ReadOnly = readOnly;
    }

    public IniSection Section { get; }

    /// <summary>1C stores tree groups as sections without Connect=. They are folders, not bases.</summary>
    public static bool IsGroupSection(IniSection s) => s.Name.Length > 0 && string.IsNullOrWhiteSpace(s.Get("Connect"));

    /// <summary>Full folder path a group section stands for: its Folder + its name.</summary>
    public static string GroupPath(IniSection s)
    {
        var parent = InfoBaseStore.NormalizeFolder(s.GetOr("Folder", "/"));
        return (parent == "/" ? "" : parent) + "/" + s.Name.Trim();
    }

    public string SourceFile { get; }
    public bool ReadOnly { get; }

    public string Name { get => Section.Name; set => Section.Name = value; }
    public string Id => Section.GetOr("ID", "");
    public string Connect { get => Section.GetOr("Connect", ""); set => Section.Set("Connect", value); }

    /// <summary>Tree folder, "/" is root, "/A/B" nested.</summary>
    public string Folder { get => Section.GetOr("Folder", "/"); set => Section.Set("Folder", value); }

    /// <summary>1C platform version mask from ibases.v8i ("8.5", "8.3.24", "8.3.24.1342" or empty = newest).</summary>
    public string Version
    {
        get => Section.GetOr("Version", "");
        set => Section.Set("Version", string.IsNullOrWhiteSpace(value) ? null : value.Trim());
    }

    /// <summary>1C client type from ibases.v8i: Auto / ThinClient / ThickClient / WebClient.</summary>
    public ClientKind Client
    {
        get => Section.GetOr("App", "Auto") switch
        {
            "ThinClient" => ClientKind.Thin,
            "ThickClient" => ClientKind.Thick,
            "WebClient" => ClientKind.Web,
            _ => ClientKind.Auto,
        };
        set => Section.Set("App", value switch
        {
            ClientKind.Thin => "ThinClient",
            ClientKind.Thick => "ThickClient",
            ClientKind.Web => "WebClient",
            _ => "Auto",
        });
    }

    public bool IsFile => Connect.TrimStart().StartsWith("File=", StringComparison.OrdinalIgnoreCase);
    public bool IsServer => Connect.Contains("Srvr=", StringComparison.OrdinalIgnoreCase);
    public bool IsWeb => Connect.TrimStart().StartsWith("ws=", StringComparison.OrdinalIgnoreCase);

    /// <summary>Value of a parameter inside the connection string, e.g. File, Srvr, Ref, ws.</summary>
    public string? ConnectParam(string name) => ConnectionString.Get(Connect, name);

    public string KindText => IsFile ? "Файловая" : IsServer ? "Серверная" : IsWeb ? "Web" : "?";

    public string Location => IsFile ? ConnectParam("File") ?? ""
        : IsServer ? $"{ConnectParam("Srvr")}\\{ConnectParam("Ref")}"
        : IsWeb ? ConnectParam("ws") ?? "" : Connect;
}

/// <summary>Helpers for 1C connection strings like File="C:\db";  Srvr="host";Ref="base";  ws="http://...";</summary>
public static class ConnectionString
{
    public static string? Get(string connect, string name)
    {
        foreach (var (k, v) in Parse(connect))
            if (k.Equals(name, StringComparison.OrdinalIgnoreCase)) return v;
        return null;
    }

    public static List<(string Key, string Value)> Parse(string s)
    {
        var res = new List<(string, string)>();
        int i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && (s[i] == ';' || char.IsWhiteSpace(s[i]))) i++;
            int eq = s.IndexOf('=', i);
            if (eq < 0) break;
            var key = s[i..eq].Trim();
            i = eq + 1;
            string val;
            if (i < s.Length && s[i] == '"')
            {
                var sb = new System.Text.StringBuilder();
                i++;
                while (i < s.Length)
                {
                    if (s[i] == '"')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        i++; break;
                    }
                    sb.Append(s[i++]);
                }
                val = sb.ToString();
                while (i < s.Length && s[i] != ';') i++;
            }
            else
            {
                int semi = s.IndexOf(';', i);
                if (semi < 0) semi = s.Length;
                val = s[i..semi].Trim();
                i = semi;
            }
            res.Add((key, val));
        }
        return res;
    }

    public static string Quote(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";

    public static string File(string path) => $"File={Quote(path)};";
    public static string Server(string srvr, string reference) => $"Srvr={Quote(srvr)};Ref={Quote(reference)};";
    public static string Web(string url) => $"ws={Quote(url)};";
}

/// <summary>Loads/saves the user's ibases.v8i plus read-only shared lists (CommonInfoBases).</summary>
public sealed class InfoBaseStore
{
    public string UserFile { get; }
    IniDocument _userDoc = new();
    public List<InfoBase> Bases { get; } = new();
    public List<string> Warnings { get; } = new();

    public InfoBaseStore(string? userFile = null)
    {
        UserFile = userFile ?? OneCPaths.UserIbasesFile;
    }

    public void Load()
    {
        Bases.Clear();
        Warnings.Clear();
        _userDoc = File.Exists(UserFile) ? IniDocument.Load(UserFile) : new IniDocument();
        Groups.Clear();
        foreach (var s in _userDoc.Sections.Where(s => s.Name.Length > 0))
        {
            if (InfoBase.IsGroupSection(s)) { Groups.Add(InfoBase.GroupPath(s)); continue; }
            Bases.Add(new InfoBase(s, UserFile, readOnly: false));
        }

        foreach (var common in OneCPaths.CommonInfoBaseFiles())
        {
            try
            {
                var doc = IniDocument.Load(common);
                foreach (var s in doc.Sections.Where(s => s.Name.Length > 0))
                    if (InfoBase.IsGroupSection(s)) Groups.Add(InfoBase.GroupPath(s));
                    else if (!Bases.Any(b => b.Id.Length > 0 && b.Id == s.Get("ID")))
                        Bases.Add(new InfoBase(s, common, readOnly: true));
            }
            catch (Exception ex) { Warnings.Add($"Не удалось прочитать общий список {common}: {ex.Message}"); }
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(UserFile)!);
        var bak = UserFile + ".smbak";
        if (File.Exists(UserFile) && !File.Exists(bak)) File.Copy(UserFile, bak); // one-time safety copy
        _userDoc.Save(UserFile);
    }

    public InfoBase Add(string name, string connect, string folder)
    {
        var s = new IniSection(name);
        s.Set("Connect", connect);
        s.Set("ID", Guid.NewGuid().ToString());
        s.Set("OrderInList", "0");
        s.Set("Folder", string.IsNullOrWhiteSpace(folder) ? "/" : folder);
        s.Set("OrderInTree", "0");
        s.Set("External", "0");
        s.Set("App", "Auto");
        s.Set("WA", "1");
        _userDoc.Sections.Add(s);
        var b = new InfoBase(s, UserFile, false);
        Bases.Add(b);
        return b;
    }

    public void Remove(InfoBase b)
    {
        if (b.ReadOnly) throw new InvalidOperationException("База из общего списка, удалить нельзя.");
        _userDoc.Sections.Remove(b.Section);
        Bases.Remove(b);
    }

    /// <summary>Folder paths of the group sections (empty groups included).</summary>
    public List<string> Groups { get; } = new();

    public IEnumerable<string> AllFolders() =>
        Bases.Select(b => NormalizeFolder(b.Folder)).Concat(Groups.Select(NormalizeFolder)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f);

    public static string NormalizeFolder(string f)
    {
        f = (f ?? "").Trim().Replace('\\', '/');
        if (!f.StartsWith('/')) f = "/" + f;
        if (f.Length > 1) f = f.TrimEnd('/');
        return f;
    }
}
