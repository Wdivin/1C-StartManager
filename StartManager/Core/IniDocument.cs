using System.Text;

namespace StartManager.Core;

/// <summary>
/// Ordered INI document that preserves section and key order and unknown keys.
/// Used for 1C files (ibases.v8i, 1CEStart.cfg) and legacy StartManager files (*.smc).
/// Keys before the first section go to a section with an empty name.
/// Section names may contain ']' (1C base names like "Base [01.01.2025]"):
/// the name is everything between the first '[' and the last ']' of the line.
/// </summary>
public sealed class IniDocument
{
    public List<IniSection> Sections { get; } = new();

    public static IniDocument Load(string path)
    {
        var text = File.ReadAllText(path, Encoding.UTF8); // detects BOM, defaults to UTF-8
        return Parse(text);
    }

    public static IniDocument Parse(string text)
    {
        var doc = new IniDocument();
        IniSection? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                current = new IniSection(trimmed[1..^1]);
                doc.Sections.Add(current);
                continue;
            }
            if (current == null)
            {
                current = new IniSection("");
                doc.Sections.Add(current);
            }
            int eq = line.IndexOf('=');
            if (eq < 0) { current.Entries.Add(new IniEntry(line, null)); continue; }
            current.Entries.Add(new IniEntry(line[..eq].Trim(), line[(eq + 1)..]));
        }
        return doc;
    }

    public string Serialize()
    {
        var sb = new StringBuilder();
        foreach (var s in Sections)
        {
            if (s.Name.Length > 0 || sb.Length > 0) sb.Append('[').Append(s.Name).Append("]\r\n");
            foreach (var e in s.Entries)
            {
                if (e.Value == null) sb.Append(e.Key).Append("\r\n");
                else sb.Append(e.Key).Append('=').Append(e.Value).Append("\r\n");
            }
        }
        return sb.ToString();
    }

    /// <summary>Atomic save in UTF-8 with BOM (format 1C expects).</summary>
    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(), new UTF8Encoding(true));
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }
}

public sealed class IniSection
{
    public IniSection(string name) { Name = name; }
    public string Name { get; set; }
    public List<IniEntry> Entries { get; } = new();

    public string? Get(string key) =>
        Entries.FirstOrDefault(e => e.Value != null && string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase))?.Value;

    public string GetOr(string key, string def) => Get(key) ?? def;

    public bool GetBool(string key) => Get(key)?.Trim() == "1";

    public void Set(string key, string? value)
    {
        var e = Entries.FirstOrDefault(x => x.Value != null && string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        if (value == null)
        {
            if (e != null) Entries.Remove(e);
            return;
        }
        if (e != null) e.Value = value;
        else Entries.Add(new IniEntry(key, value));
    }
}

public sealed class IniEntry
{
    public IniEntry(string key, string? value) { Key = key; Value = value; }
    public string Key { get; set; }
    public string? Value { get; set; }
}
