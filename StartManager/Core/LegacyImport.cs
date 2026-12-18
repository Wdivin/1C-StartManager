using System.Globalization;

namespace StartManager.Core;

/// <summary>
/// Imports per-base settings of the old StartManager 1.4 (SMSettings\&lt;user&gt;\v8config.smc).
/// Bases themselves come from ibases.v8i; the old file only adds logins, storage, flags.
/// Old passwords are stored with an unknown proprietary cipher, so they are not imported:
/// such bases are marked "password needs re-entry".
/// </summary>
public static class LegacyImport
{
    public sealed record Result(int Imported, int Skipped, int PasswordsToReenter, int BackupScripts);

    /// <summary>Looks for SMSettings\&lt;user&gt;\v8config.smc near the exe (..\Original, ..\..\Original, etc.).</summary>
    public static string? FindDefault()
    {
        var user = Environment.UserName;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir != null; i++, dir = dir.Parent)
        {
            foreach (var root in new[] { dir.FullName, Path.Combine(dir.FullName, "Original") })
            {
                var p = Path.Combine(root, "SMSettings", user, "v8config.smc");
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }

    public static Result Import(string v8configPath, InfoBaseStore store, AppSettings settings, bool overwrite)
    {
        var doc = IniDocument.Load(v8configPath);
        int imported = 0, skipped = 0, pwd = 0;
        foreach (var s in doc.Sections)
        {
            var id = s.Name.Trim();
            if (!Guid.TryParse(id, out _)) continue;
            if (!store.Bases.Any(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase))) { skipped++; continue; }
            if (settings.Bases.ContainsKey(id) && !overwrite) { skipped++; continue; }

            var x = new BaseExtras
            {
                Arch = s.GetBool("x64Bit") ? Arch.X64 : Arch.Auto,
                RunAsAdmin = s.GetBool("RunAsAdmin"),
                OsAuthentication = s.GetBool("OSAuthentication"),
                UseEnterpriseLogin = s.GetBool("UserLoginEnt"),
                EnterpriseUser = s.GetOr("EntUser", ""),
                UseDesignerLogin = s.GetBool("UserLoginCnf"),
                DesignerUser = s.GetOr("CfgUser", ""),
                UseStorage = s.GetBool("UserStorage"),
                StorageDir = s.GetOr("StorageDir", ""),
                StorageUser = s.GetOr("StorageUser", ""),
                Favorite = s.GetBool("Favorite"),
                Note = s.GetOr("Note", ""),
                BackupFolder = s.GetOr("BackupFolder", ""),
                BackupPrefix = s.GetOr("BackupPrefix", ""),
                BackupScriptId = s.GetOr("BackupScriptID", ""),
            };
            if (DateTime.TryParseExact(s.Get("LaunchDate"), "dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                x.LastLaunch = d;

            bool hadPwd = !string.IsNullOrEmpty(s.Get("EntPassword")) || !string.IsNullOrEmpty(s.Get("CfgPassword"))
                          || !string.IsNullOrEmpty(s.Get("StoragePassword"));
            if (hadPwd) { x.PasswordNeedsReentry = true; pwd++; }

            settings.Bases[id] = x;
            imported++;
        }
        int scripts = ImportBackupScripts(Path.Combine(Path.GetDirectoryName(v8configPath)!, "BackupScripts"), settings);
        settings.LegacyImportDone = true;
        return new Result(imported, skipped, pwd, scripts);
    }

    /// <summary>Old *.bks backup scenarios. FormatId: 0 = DT, 1 = CF, 2 = ZIP/7z archive, 3 = RAR.</summary>
    public static int ImportBackupScripts(string dir, AppSettings settings)
    {
        if (!Directory.Exists(dir)) return 0;
        int n = 0;
        foreach (var f in Directory.EnumerateFiles(dir, "*.bks"))
        {
            try
            {
                var doc = IniDocument.Load(f);
                IniSection Sec(string name) => doc.Sections.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? new IniSection(name);
                var info = Sec("INFO"); var file = Sec("FILE"); var target = Sec("TARGET"); var arc = Sec("ARCHIVE");
                var id = file.GetOr("ID", "");
                if (id.Length == 0) continue;
                var name = info.GetOr("Name", id);
                var format = file.GetOr("FormatId", "0") switch
                {
                    "1" => BackupFormat.Cf,
                    "2" => name.Contains("7z", StringComparison.OrdinalIgnoreCase) ? BackupFormat.SevenZip : BackupFormat.Zip,
                    "3" => BackupFormat.Rar,
                    _ => BackupFormat.Dt,
                };
                var targets = new List<string>();
                for (int i = 1; i <= 3; i++)
                    if (target.GetBool($"UseLocalFolder{i}")) targets.Add(target.GetOr($"LocalFolder{i}", ""));
                if (targets.Count == 0) targets.Add("");
                int.TryParse(arc.GetOr("SplitVolume", "0"), out var split);
                if (arc.GetOr("VolumUnit", "mb").Equals("gb", StringComparison.OrdinalIgnoreCase)) split *= 1024;

                var script = new BackupScript
                {
                    Id = id,
                    Name = name,
                    Description = info.GetOr("Descr", ""),
                    Format = format,
                    FileNameTemplate = file.GetOr("FName", "{Prefix}_{IBName}_{Date4}"),
                    Targets = targets,
                    SplitVolumeMb = Math.Max(0, split),
                };
                settings.BackupScripts.RemoveAll(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
                settings.BackupScripts.Add(script);
                n++;
            }
            catch { /* broken script file — skip */ }
        }
        return n;
    }
}
