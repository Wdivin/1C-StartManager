using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace StartManager.Core;

public sealed record UpdateInfo(string Tag, Version Version, string Notes, string AssetName, string DownloadUrl, long Size);

/// <summary>Updates from the public GitHub releases of the project (plain HTTPS, nothing to log in to).</summary>
public static class Updater
{
    public const string Repo = "Wdivin/1C-StartManager";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases";
    const string LatestApi = "https://api.github.com/repos/" + Repo + "/releases/latest";

    public static string CurrentText =>
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];

    /// <summary>Numeric part of the current version; a "-dev" build counts as older than the same release.</summary>
    public static (Version Version, bool Prerelease) Current
    {
        get
        {
            var t = CurrentText;
            var dash = t.IndexOf('-');
            return (ParseVersion(dash < 0 ? t : t[..dash]), dash >= 0);
        }
    }

    public static Version ParseVersion(string s) => Version.TryParse(s.TrimStart('v', 'V'), out var v) ? Normalize(v) : new Version(0, 0, 0, 0);
    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    public static bool IsNewer(Version release, Version current, bool currentIsPrerelease) =>
        release > current || (release == current && currentIsPrerelease);

    /// <summary>Which release file matches the running exe: the large self-contained one or the small one.</summary>
    public static string AssetForThisExe()
    {
        var exe = Environment.ProcessPath ?? "";
        if (Path.GetFileName(exe).Contains("standalone", StringComparison.OrdinalIgnoreCase)) return "StartManager-standalone.exe";
        try { if (new FileInfo(exe).Length > 20_000_000) return "StartManager-standalone.exe"; } catch { }
        return "StartManager.exe";
    }

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("1C-StartManager", CurrentText.Length > 0 ? CurrentText : "2"));
        return c;
    }

    /// <summary>Returns the newest release if it is newer than this exe, otherwise null. Throws with a readable message.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default, (Version, bool)? currentOverride = null)
    {
        using var http = Client();
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var resp = await http.GetAsync(LatestApi, ct);
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"GitHub ответил {(int)resp.StatusCode} {resp.ReasonPhrase}.");
        return Parse(await resp.Content.ReadAsStringAsync(ct), AssetForThisExe(), currentOverride ?? Current);
    }

    /// <summary>Picks the matching file from a GitHub "release" JSON (separate for testing).</summary>
    public static UpdateInfo? Parse(string json, string assetName, (Version Version, bool Prerelease) current)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var tag = r.GetProperty("tag_name").GetString() ?? "";
        var notes = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        if (!r.TryGetProperty("assets", out var assets)) return null;
        foreach (var a in assets.EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != assetName) continue;
            var rv = ParseVersion(tag);
            if (!IsNewer(rv, current.Version, current.Prerelease)) return null;
            return new UpdateInfo(tag, rv, notes, assetName, a.GetProperty("browser_download_url").GetString() ?? "", a.GetProperty("size").GetInt64());
        }
        return null;
    }

    /// <summary>
    /// Downloads the release file and puts it in place of the running exe (the running file is renamed to .old,
    /// which Windows allows). The caller then starts the new exe with --after-update and exits.
    /// </summary>
    public static async Task<string> DownloadAndReplaceAsync(UpdateInfo u, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Не удалось определить путь к программе.");
        var tmp = exe + ".download";
        try
        {
            using (var http = Client())
            using (var resp = await http.GetAsync(u.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? u.Size;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(tmp);
                var buf = new byte[81920];
                long done = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0) progress?.Report((int)(done * 100 / total));
                }
            }
            var len = new FileInfo(tmp).Length;
            if (len < 100_000 || (u.Size > 0 && len != u.Size)) throw new InvalidOperationException("Файл обновления скачан не полностью — обновление отменено.");

            var old = exe + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);
            try { File.Move(tmp, exe); }
            catch { File.Move(old, exe); throw; } // put the working exe back
            return exe;
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
    }

    /// <summary>Removes the previous exe left after an update.</summary>
    public static void CleanupOld()
    {
        try { var old = (Environment.ProcessPath ?? "") + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
    }
}
