using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace StartManager.Core;

public enum BackupFormat { Dt, Cf, Zip, SevenZip, Rar }

/// <summary>Backup scenario, like "Сценарии резервирования" of StartManager 1.4.</summary>
public sealed class BackupScript
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public BackupFormat Format { get; set; }

    /// <summary>File name template without extension. See <see cref="Backup.ExpandName"/>.</summary>
    public string FileNameTemplate { get; set; } = "{Prefix}_{IBName}_{Date4}";

    /// <summary>Up to 3 target folders. Empty entry = the base's own backup folder.</summary>
    public List<string> Targets { get; set; } = new() { "" };

    /// <summary>0 = store, 1 = fast, 2 = normal, 3 = maximum (archives only).</summary>
    public int Compression { get; set; } = 2;

    /// <summary>Split volume size in MB for 7z/rar (0 = no split).</summary>
    public int SplitVolumeMb { get; set; }

    /// <summary>Keep only N newest copies of this base per target (0 = keep all).</summary>
    public int KeepLast { get; set; }

    /// <summary>ZIP/7z/RAR: archive the whole base folder, not only 1Cv8.1CD.</summary>
    public bool WholeFolder { get; set; }

    public bool NeedsFileBase => Format is BackupFormat.Zip or BackupFormat.SevenZip or BackupFormat.Rar;

    public string Extension => Format switch
    {
        BackupFormat.Dt => ".dt",
        BackupFormat.Cf => ".cf",
        BackupFormat.Zip => ".zip",
        BackupFormat.SevenZip => ".7z",
        _ => ".rar",
    };

    public override string ToString() => Name;

    public static List<BackupScript> Defaults() => new()
    {
        new() { Id = "DDAEEA9B6A18", Name = "Выгрузка данных информационной базы (*.dt)", Description = "Выгрузка через Конфигуратор (/DumpIB). Нужен монопольный доступ.", Format = BackupFormat.Dt },
        new() { Id = "B357EE8141B9", Name = "Выгрузка конфигурации (*.cf)", Description = "Выгрузка конфигурации через Конфигуратор (/DumpCfg).", Format = BackupFormat.Cf },
        new() { Id = "76C97D75F874", Name = "Архив файловой базы (*.zip)", Description = "Только для файловой базы: архив 1Cv8.1CD.", Format = BackupFormat.Zip },
    };
}

public sealed record BackupFile(string Path, DateTime Created, long Size, BackupFormat Format);

/// <summary>Runs backups and restores. Progress lines go to the log callback.</summary>
public sealed class Backup
{
    readonly IReadOnlyList<Platform> _platforms;
    readonly Action<string> _log;

    public Backup(IReadOnlyList<Platform> platforms, Action<string> log)
    {
        _platforms = platforms;
        _log = log;
    }

    /// <summary>
    /// Placeholders: {Prefix} — base prefix (or base name if empty), {IBName} — base name,
    /// {Date} yyyy-MM-dd, {Time} HH-mm-ss, {Date4} yyyy-MM-dd_HH-mm-ss, {Script} — scenario name, {Version} — platform.
    /// </summary>
    public static string ExpandName(string template, InfoBase b, BaseExtras x, BackupScript s, DateTime now)
    {
        var prefix = string.IsNullOrWhiteSpace(x.BackupPrefix) ? "" : x.BackupPrefix.Trim();
        var name = (template ?? "{IBName}_{Date4}")
            .Replace("{Prefix}", prefix, StringComparison.OrdinalIgnoreCase)
            .Replace("{IBName}", b.Name, StringComparison.OrdinalIgnoreCase)
            .Replace("{Date4}", now.ToString("yyyy-MM-dd_HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Date}", now.ToString("yyyy-MM-dd"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Time}", now.ToString("HH-mm-ss"), StringComparison.OrdinalIgnoreCase)
            .Replace("{Script}", s.Name, StringComparison.OrdinalIgnoreCase);
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim('_', ' ', '.');
        while (name.Contains("__")) name = name.Replace("__", "_");
        return name.Length == 0 ? "backup" : name;
    }

    public static List<string> ResolveTargets(BackupScript s, BaseExtras x, string defaultFolder)
    {
        var res = new List<string>();
        foreach (var t in s.Targets.Take(3))
        {
            var dir = string.IsNullOrWhiteSpace(t)
                ? (string.IsNullOrWhiteSpace(x.BackupFolder) ? defaultFolder : x.BackupFolder)
                : t;
            if (string.IsNullOrWhiteSpace(dir)) continue;
            dir = Environment.ExpandEnvironmentVariables(dir.Trim());
            if (!res.Contains(dir, StringComparer.OrdinalIgnoreCase)) res.Add(dir);
        }
        return res;
    }

    /// <summary>Creates the backup in the first target and copies it to the others. Returns created files.</summary>
    public async Task<List<string>> RunAsync(InfoBase b, BaseExtras x, BackupScript s, string defaultFolder, CancellationToken ct)
    {
        var targets = ResolveTargets(s, x, defaultFolder);
        if (targets.Count == 0)
            throw new BackupException("Не задан каталог для резервных копий (в параметрах базы или в сценарии).");
        if (s.NeedsFileBase && !b.IsFile)
            throw new BackupException("Архивирование каталога возможно только для файловой базы. Для серверной используйте выгрузку в DT.");

        var now = DateTime.Now;
        var fileName = ExpandName(s.FileNameTemplate, b, x, s, now) + s.Extension;
        Directory.CreateDirectory(targets[0]);
        var main = Path.Combine(targets[0], fileName);
        _log($"База: {b.Name}");
        _log($"Сценарий: {s.Name}");
        _log($"Файл: {main}");

        var created = new List<string>();
        switch (s.Format)
        {
            case BackupFormat.Dt: await RunDesignerAsync(b, x, $"/DumpIB {Q(main)}", ct); created.Add(main); break;
            case BackupFormat.Cf: await RunDesignerAsync(b, x, $"/DumpCfg {Q(main)}", ct); created.Add(main); break;
            case BackupFormat.Zip: await Task.Run(() => MakeZip(b, s, main, ct), ct); created.Add(main); break;
            default: created.AddRange(await RunExternalArchiverAsync(b, s, main, ct)); break;
        }
        foreach (var f in created)
            if (!File.Exists(f)) throw new BackupException($"Файл копии не создан: {f}");

        foreach (var t in targets.Skip(1))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                Directory.CreateDirectory(t);
                foreach (var f in created.ToList())
                {
                    var dst = Path.Combine(t, Path.GetFileName(f));
                    _log($"Копирование в {t}…");
                    await Task.Run(() => File.Copy(f, dst, true), ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log($"⚠ Не удалось скопировать в {t}: {ex.Message}");
            }
        }

        if (s.KeepLast > 0)
            foreach (var t in targets) Prune(t, b, x, s);

        var size = created.Sum(f => new FileInfo(f).Length);
        _log($"Готово. Размер: {FormatSize(size)}");
        return created;
    }

    /// <summary>Lists existing copies of the base in all folders of all scripts (newest first).</summary>
    public static List<BackupFile> ListCopies(InfoBase b, BaseExtras x, IEnumerable<BackupScript> scripts, string defaultFolder)
    {
        var dirs = scripts.SelectMany(s => ResolveTargets(s, x, defaultFolder)).Distinct(StringComparer.OrdinalIgnoreCase);
        var res = new List<BackupFile>();
        foreach (var d in dirs.Where(Directory.Exists))
        {
            foreach (var s in scripts)
            {
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(d, "*" + s.Extension); } catch { continue; }
                foreach (var f in files)
                {
                    if (!BelongsTo(Path.GetFileName(f), b, x, s)) continue;
                    if (res.Any(r => string.Equals(r.Path, f, StringComparison.OrdinalIgnoreCase))) continue;
                    var fi = new FileInfo(f);
                    res.Add(new BackupFile(f, fi.LastWriteTime, fi.Length, s.Format));
                }
            }
        }
        return res.OrderByDescending(r => r.Created).ToList();
    }

    /// <summary>A copy belongs to the base when its name matches the template with any date.</summary>
    static bool BelongsTo(string fileName, InfoBase b, BaseExtras x, BackupScript s)
    {
        var probe = ExpandName(s.FileNameTemplate, b, x, s, new DateTime(2000, 1, 1, 0, 0, 0));
        // Text before the first date marker is a stable per-base prefix.
        var markers = new[] { "2000-01-01", "00-00-00" };
        int cut = markers.Select(m => probe.IndexOf(m, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(probe.Length).Min();
        var stable = probe[..cut];
        if (stable.Length == 0) stable = probe;
        return fileName.StartsWith(stable, StringComparison.OrdinalIgnoreCase);
    }

    void Prune(string dir, InfoBase b, BaseExtras x, BackupScript s)
    {
        try
        {
            var mine = Directory.EnumerateFiles(dir, "*" + s.Extension)
                .Where(f => BelongsTo(Path.GetFileName(f), b, x, s))
                .Select(f => new FileInfo(f)).OrderByDescending(f => f.LastWriteTime).ToList();
            foreach (var old in mine.Skip(s.KeepLast))
            {
                old.Delete();
                _log($"Удалена старая копия: {old.Name}");
            }
        }
        catch (Exception ex) { _log($"⚠ Очистка старых копий в {dir}: {ex.Message}"); }
    }

    // ---------- Restore ----------

    public async Task RestoreAsync(InfoBase b, BaseExtras x, BackupFile copy, CancellationToken ct)
    {
        _log($"Восстановление «{b.Name}» из {copy.Path}");
        switch (copy.Format)
        {
            case BackupFormat.Dt:
                await RunDesignerAsync(b, x, $"/RestoreIB {Q(copy.Path)}", ct);
                break;
            case BackupFormat.Cf:
                await RunDesignerAsync(b, x, $"/LoadCfg {Q(copy.Path)} /UpdateDBCfg", ct);
                break;
            default:
                await Task.Run(() => RestoreArchive(b, copy, ct), ct);
                break;
        }
        _log("Восстановление завершено.");
    }

    void RestoreArchive(InfoBase b, BackupFile copy, CancellationToken ct)
    {
        if (!b.IsFile) throw new BackupException("Распаковка архива возможна только в файловую базу.");
        var dir = b.ConnectParam("File")!;
        var cd = Path.Combine(dir, "1Cv8.1CD");
        if (File.Exists(cd) && IsLocked(cd)) throw new BackupException("База открыта (файл 1Cv8.1CD занят). Закройте все сеансы и повторите.");

        var tmp = Path.Combine(dir, "_restore_" + DateTime.Now.ToString("yyyyMMddHHmmss"));
        Directory.CreateDirectory(tmp);
        try
        {
            if (copy.Format == BackupFormat.Zip) ZipFile.ExtractToDirectory(copy.Path, tmp);
            else
            {
                var (exe, kind) = FindArchiver(copy.Format) ?? throw new BackupException("Не найден архиватор для распаковки (7-Zip или WinRAR).");
                var args = kind == "7z" ? $"x -y -o{Q(tmp)} {Q(copy.Path)}" : $"x -y {Q(copy.Path)} {Q(tmp + "\\")}";
                RunProcess(exe, args, ct).GetAwaiter().GetResult();
            }
            var newCd = Directory.EnumerateFiles(tmp, "1Cv8.1CD", SearchOption.AllDirectories).FirstOrDefault()
                        ?? throw new BackupException("В архиве нет файла 1Cv8.1CD.");
            if (File.Exists(cd))
            {
                var keep = cd + ".before-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Move(cd, keep);
                _log($"Текущая база сохранена как {Path.GetFileName(keep)}");
            }
            File.Move(newCd, cd);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    // ---------- Formats ----------

    void MakeZip(InfoBase b, BackupScript s, string zipPath, CancellationToken ct)
    {
        var files = SourceFiles(b, s);
        var level = s.Compression switch
        {
            0 => CompressionLevel.NoCompression,
            1 => CompressionLevel.Fastest,
            3 => CompressionLevel.SmallestSize,
            _ => CompressionLevel.Optimal,
        };
        var root = b.ConnectParam("File")!;
        var tmp = zipPath + ".part";
        using (var fs = File.Create(tmp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            foreach (var f in files)
            {
                ct.ThrowIfCancellationRequested();
                var rel = Path.GetRelativePath(root, f);
                _log($"  + {rel} ({FormatSize(new FileInfo(f).Length)})");
                var entry = zip.CreateEntry(rel.Replace('\\', '/'), level);
                entry.LastWriteTime = File.GetLastWriteTime(f);
                using var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var dst = entry.Open();
                src.CopyTo(dst);
            }
        }
        File.Move(tmp, zipPath, true);
    }

    async Task<List<string>> RunExternalArchiverAsync(InfoBase b, BackupScript s, string archive, CancellationToken ct)
    {
        var (exe, kind) = FindArchiver(s.Format)
            ?? throw new BackupException(s.Format == BackupFormat.Rar
                ? "Не найден WinRAR (rar.exe). Установите WinRAR или выберите ZIP/7z."
                : "Не найден 7-Zip (7z.exe). Установите 7-Zip или выберите ZIP.");
        var files = SourceFiles(b, s);
        var root = b.ConnectParam("File")!;
        var list = Path.GetTempFileName();
        await File.WriteAllLinesAsync(list, files.Select(f => Path.GetRelativePath(root, f)), new UTF8Encoding(false), ct);
        try
        {
            string args;
            if (kind == "7z")
            {
                int mx = s.Compression switch { 0 => 0, 1 => 1, 3 => 9, _ => 5 };
                args = $"a -t7z -mx={mx} -scsUTF-8 {(s.SplitVolumeMb > 0 ? $"-v{s.SplitVolumeMb}m " : "")}{Q(archive)} @{Q(list)}";
            }
            else
            {
                int m = s.Compression switch { 0 => 0, 1 => 1, 3 => 5, _ => 3 };
                args = $"a -m{m} -ep2 -scuf {(s.SplitVolumeMb > 0 ? $"-v{s.SplitVolumeMb}m " : "")}{Q(archive)} @{Q(list)}";
            }
            await RunProcess(exe, args, ct, workDir: root);
        }
        finally { File.Delete(list); }

        // Split archives produce name.7z.001… / name.part1.rar…
        var dir = Path.GetDirectoryName(archive)!;
        var stem = Path.GetFileNameWithoutExtension(archive);
        var produced = File.Exists(archive) ? new List<string> { archive }
            : Directory.EnumerateFiles(dir, stem + "*").ToList();
        if (produced.Count == 0) throw new BackupException("Архиватор не создал файл.");
        return produced;
    }

    List<string> SourceFiles(InfoBase b, BackupScript s)
    {
        var dir = b.ConnectParam("File");
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) throw new BackupException($"Каталог базы не найден: {dir}");
        var cd = Path.Combine(dir, "1Cv8.1CD");
        if (!File.Exists(cd)) throw new BackupException($"В каталоге нет файла 1Cv8.1CD: {dir}");
        if (IsLocked(cd))
            _log("⚠ База открыта в 1С — копия может оказаться несогласованной. Лучше закрыть все сеансы.");
        if (!s.WholeFolder) return new List<string> { cd };
        return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".lck", StringComparison.OrdinalIgnoreCase)
                        && !Path.GetFileName(f).StartsWith("_restore_", StringComparison.OrdinalIgnoreCase)
                        && !f.Contains(".before-restore-", StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    static (string Exe, string Kind)? FindArchiver(BackupFormat f)
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (f == BackupFormat.Rar)
        {
            foreach (var p in new[] { Path.Combine(pf, "WinRAR", "Rar.exe"), Path.Combine(pf86, "WinRAR", "Rar.exe") })
                if (File.Exists(p)) return (p, "rar");
            return null;
        }
        foreach (var p in new[] { Path.Combine(pf, "7-Zip", "7z.exe"), Path.Combine(pf86, "7-Zip", "7z.exe") })
            if (File.Exists(p)) return (p, "7z");
        return null;
    }

    public static bool IsLocked(string file)
    {
        try
        {
            using var _ = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return false; }
    }

    // ---------- 1C designer batch ----------

    async Task RunDesignerAsync(InfoBase b, BaseExtras x, string command, CancellationToken ct)
    {
        if (b.IsWeb) throw new BackupException("Для web-базы выгрузка через Конфигуратор недоступна.");
        var platform = PlatformRegistry.Resolve(_platforms, b.Version, x.Arch, needThick: true)
            ?? throw new BackupException("Не найдена платформа 1С с конфигуратором для этой базы.");
        if (string.IsNullOrWhiteSpace(b.Version) && b.Section.Get("DefaultVersion") is { Length: > 0 } dv)
            platform = PlatformRegistry.Resolve(_platforms.Where(p => PlatformRegistry.MatchesMask(p.Version, dv)).ToList(), dv, x.Arch, true) ?? platform;

        var outLog = Path.Combine(Path.GetTempPath(), $"sm_{Guid.NewGuid():N}.log");
        var args = new StringBuilder("DESIGNER /IBConnectionString " + Q(b.Connect));
        var safe = new StringBuilder(args.ToString());
        if (x.OsAuthentication) { args.Append(" /WA+"); safe.Append(" /WA+"); }
        else if (x.UseDesignerLogin && !string.IsNullOrEmpty(x.DesignerUser))
        {
            var login = " /WA- /N " + Q(x.DesignerUser);
            args.Append(login); safe.Append(login);
            var pwd = Secret.Unprotect(x.DesignerPassword);
            if (!string.IsNullOrEmpty(pwd)) { args.Append(" /P ").Append(Q(pwd)); safe.Append(" /P \"***\""); }
        }
        var tail = $" {command} /Out {Q(outLog)} /DisableStartupDialogs /DisableStartupMessages /DisableSplash";
        args.Append(tail);
        _log($"Платформа: {platform}");
        _log($"> 1cv8.exe {safe}{tail}");

        int code;
        try { code = await RunProcess(platform.ThickExe, args.ToString(), ct); }
        finally
        {
            if (File.Exists(outLog))
            {
                var text = ReadOutLog(outLog).Trim();
                if (text.Length > 0) foreach (var line in text.Split('\n')) _log("1С: " + line.TrimEnd('\r'));
                try { File.Delete(outLog); } catch { }
            }
        }
        if (code != 0) throw new BackupException($"1С завершилась с ошибкой (код {code}). Подробности — в сообщениях 1С выше.");
    }

    /// <summary>/Out log of 1C is in the system ANSI code page or UTF-8 depending on version.</summary>
    static string ReadOutLog(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try { return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
        catch
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1251).GetString(bytes);
        }
    }

    static async Task<int> RunProcess(string exe, string args, CancellationToken ct, string? workDir = null)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = workDir ?? Path.GetDirectoryName(exe)!,
        };
        using var p = Process.Start(psi) ?? throw new BackupException($"Не удалось запустить {exe}");
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { }
            throw;
        }
        return p.ExitCode;
    }

    static string Q(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";

    public static string FormatSize(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.##} ГБ" :
        b >= 1L << 20 ? $"{b / (double)(1L << 20):0.#} МБ" :
        $"{b / 1024.0:0} КБ";
}

public sealed class BackupException(string message) : Exception(message);
