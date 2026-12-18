using System.Diagnostics;

namespace StartManager.Core;

/// <summary>
/// Headless self test (StartManager.exe --selftest): creates a throwaway file base in %TEMP%,
/// exercises scan / backup / restore / cache deletion on it and writes a report. Touches neither
/// ibases.v8i nor real 1C caches.
/// </summary>
public static class SelfTest
{
    public static void Run(string reportPath, string? legacyDir)
    {
        var lines = new List<string>();
        void Log(string s) { lines.Add(s); File.WriteAllLines(reportPath, lines); }
        int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; Log((ok ? "PASS " : "FAIL ") + what); }

        var root = Path.Combine(Path.GetTempPath(), "sm_selftest_" + DateTime.Now.ToString("HHmmss"));
        var baseDir = Path.Combine(root, "Bases", "TestBase");
        var bkDir = Path.Combine(root, "Backups");
        var bkDir2 = Path.Combine(root, "Backups2");
        Directory.CreateDirectory(baseDir);
        var cachesBefore = CacheCleaner.Find(false, withSize: false).Select(c => c.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            var platforms = PlatformRegistry.Discover();
            var p = platforms.FirstOrDefault(x => x.HasThick);
            Check(p != null, $"platform found: {p}");
            if (p == null) return;

            // 1. Create empty file base (batch mode, hidden)
            var outLog = Path.Combine(root, "create.log");
            var psi = new ProcessStartInfo(p.ThickExe, $"CREATEINFOBASE File=\"{baseDir}\" /Out \"{outLog}\" /DisableStartupDialogs")
            { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            using (var proc = Process.Start(psi)!) { if (!proc.WaitForExit(180_000)) proc.Kill(true); Log($"create exit code {proc.ExitCode}"); }
            Check(File.Exists(Path.Combine(baseDir, "1Cv8.1CD")), "CREATEINFOBASE created 1Cv8.1CD");

            // 2. Scanner finds it as unregistered, and not when registered
            var found = BaseScanner.Scan(new[] { root }, Array.Empty<InfoBase>(), null, CancellationToken.None);
            Check(found.Count == 1 && BaseScanner.Normalize(found[0].Folder) == BaseScanner.Normalize(baseDir), $"scan found {found.Count}: {found.FirstOrDefault()?.Folder} name='{found.FirstOrDefault()?.SuggestedName}'");

            var sec = new IniSection("SelfTest Base");
            sec.Set("Connect", ConnectionString.File(baseDir));
            sec.Set("ID", Guid.NewGuid().ToString());
            var b = new InfoBase(sec, "memory", false);
            var found2 = BaseScanner.Scan(new[] { root }, new[] { b }, null, CancellationToken.None);
            Check(found2.Count == 0, "scan skips registered base");

            var x = new BaseExtras { BackupFolder = bkDir, BackupPrefix = "ST" };
            var bk = new Backup(platforms, s => Log("    " + s));

            // 3. ZIP with copy to 2nd folder and keep-last pruning
            var zip = new BackupScript { Name = "zip", Format = BackupFormat.Zip, Targets = new() { "", bkDir2 }, KeepLast = 2 };
            for (int i = 0; i < 3; i++)
            {
                bk.RunAsync(b, x, zip, "", CancellationToken.None).GetAwaiter().GetResult();
                Thread.Sleep(1100); // distinct timestamps in names
            }
            Check(Directory.GetFiles(bkDir, "*.zip").Length == 2, $"zip keep-last=2 in folder 1 ({Directory.GetFiles(bkDir, "*.zip").Length})");
            Check(Directory.GetFiles(bkDir2, "*.zip").Length == 2, $"zip copied + pruned in folder 2 ({Directory.GetFiles(bkDir2, "*.zip").Length})");

            // 4. DT and CF via designer batch
            var dt = new BackupScript { Name = "dt", Format = BackupFormat.Dt };
            try { bk.RunAsync(b, x, dt, "", CancellationToken.None).GetAwaiter().GetResult(); } catch (Exception ex) { Log("    dt error: " + ex.Message); }
            Check(Directory.GetFiles(bkDir, "*.dt").Length == 1, "DT dump created");
            var cf = new BackupScript { Name = "cf", Format = BackupFormat.Cf };
            try { bk.RunAsync(b, x, cf, "", CancellationToken.None).GetAwaiter().GetResult(); } catch (Exception ex) { Log("    cf error: " + ex.Message); }
            Check(Directory.GetFiles(bkDir, "*.cf").Length == 1, "CF dump created");

            // 5. Copies list (only this base's copies)
            var copies = Backup.ListCopies(b, x, new[] { zip, dt, cf }, "");
            Check(copies.Count >= 4, $"list copies: {copies.Count}");

            // 6. Restore from ZIP and from DT
            var zipCopy = copies.First(c => c.Format == BackupFormat.Zip);
            bk.RestoreAsync(b, x, zipCopy, CancellationToken.None).GetAwaiter().GetResult();
            Check(File.Exists(Path.Combine(baseDir, "1Cv8.1CD")) && Directory.GetFiles(baseDir, "*.before-restore-*").Length == 1, "zip restore replaced 1CD and kept previous");
            var dtCopy = copies.FirstOrDefault(c => c.Format == BackupFormat.Dt);
            if (dtCopy != null)
            {
                try { bk.RestoreAsync(b, x, dtCopy, CancellationToken.None).GetAwaiter().GetResult(); Check(true, "DT restore"); }
                catch (Exception ex) { Check(false, "DT restore: " + ex.Message); }
            }

            // 7. Name template
            var nm = Backup.ExpandName("{Prefix}_{IBName}_{Date4}", b, x, zip, new DateTime(2025, 1, 2, 3, 4, 5));
            Check(nm == "ST_SelfTest Base_2025-01-02_03-04-05", "name template: " + nm);

            // 8. Cache: find is read-only here; delete is tested on a fake folder
            var caches = CacheCleaner.Find(false, withSize: true);
            Log($"INFO real cache folders of current user: {caches.Count}, program {caches.Count(c => !c.IsUserCache)}, user {caches.Count(c => c.IsUserCache)}");
            var fake = Path.Combine(root, "cache", Guid.NewGuid().ToString());
            Directory.CreateDirectory(Path.Combine(fake, "sub"));
            File.WriteAllText(Path.Combine(fake, "sub", "f.bin"), new string('x', 5000));
            var r = CacheCleaner.Delete(new[] { new CacheCleaner.CacheDir(fake, "x", false, "test", 0) });
            Check(r.Deleted == 1 && !Directory.Exists(fake) && r.Freed == 5000, $"cache delete fake folder (freed {r.Freed})");

            // 9. Legacy backup scripts import
            if (legacyDir != null)
            {
                var s = new AppSettings();
                s.BackupScripts.Clear();
                var n = LegacyImport.ImportBackupScripts(legacyDir, s);
                Check(n >= 3, $"legacy .bks import: {n} -> " + string.Join("; ", s.BackupScripts.Select(q => $"{q.Name} [{q.Format}]")));
            }

            // 10. Base list copies on a throwaway ibases.v8i (the real one is never touched)
            {
                var lsDir = Path.Combine(root, "lists");
                Directory.CreateDirectory(lsDir);
                var v8i = Path.Combine(lsDir, "ibases.v8i");
                var st = AppSettings.Load(Path.Combine(lsDir, "settings.json"));
                var store = new InfoBaseStore(v8i);
                store.Load();
                var a1 = store.Add("База А", ConnectionString.File(@"C:\A"), "/Тест");
                var a2 = store.Add("База Б", ConnectionString.Server("srv", "b"), "/");
                st.For(a1.Id).Favorite = true;
                st.For(a1.Id).EnterpriseUser = "Админ";
                store.Save();
                Check(ListBackup.AutoSave(v8i, st) != null, "list autosave creates first copy");
                Check(ListBackup.AutoSave(v8i, st) == null, "list autosave skips unchanged list");
                var manual = ListBackup.Create(v8i, st, auto: false, comment: "ручная");

                store.Remove(a2);
                st.Bases.Remove(a1.Id);
                store.Save();
                Check(ListBackup.AutoSave(v8i, st) != null, "list autosave after change");
                var (txt, ex2) = ListBackup.Read(manual.Path);
                int added = ListBackup.Restore(txt, ex2, v8i, st, replace: false);
                store.Load();
                Check(added == 1 && store.Bases.Count == 2, $"list merge adds missing base ({added}, now {store.Bases.Count})");
                Check(st.Bases.TryGetValue(a1.Id, out var back) && back.Favorite && back.EnterpriseUser == "Админ", "list restore brings back favorites/logins");

                store.Add("База В", ConnectionString.File(@"C:\V"), "/");
                store.Save();
                int replaced = ListBackup.Restore(txt, ex2, v8i, st, replace: true);
                store.Load();
                Check(replaced == 2 && store.Bases.Count == 2 && store.Bases.All(q => q.Name != "База В"), "list replace restores exact copy");

                st.ListAutoKeep = 2;
                for (int i = 0; i < 4; i++)
                {
                    store.Add("Tmp" + i, ConnectionString.File(@"C:\T" + i), "/");
                    store.Save();
                    Thread.Sleep(1100);
                    ListBackup.AutoSave(v8i, st);
                }
                var all = ListBackup.List(st);
                Check(all.Count(q => q.Auto) == 2 && all.Any(q => !q.Auto && q.Comment == "ручная"), $"list prune keeps 2 auto + manual ({all.Count(q => q.Auto)} auto, {all.Count(q => !q.Auto)} manual)");
            }

            // 11. Launch parameters
            {
                var sec2 = new IniSection("P");
                sec2.Set("Connect", ConnectionString.File(baseDir));
                var pb = new InfoBase(sec2, "memory", false);
                var px = new BaseExtras { ExtraArgs = "/UC 123 /P \"secret pwd\"", ExternalProcessing = @"C:\x\a b.epf" };
                var plan = Launcher.Build(pb, px, LaunchMode.Enterprise, platforms);
                Check(plan.Arguments.Contains("/Execute \"C:\\x\\a b.epf\"") && plan.Arguments.Contains("/UC 123"), "launch: /Execute and extra keys");
                Check(!plan.SafeArguments.Contains("secret") && plan.SafeArguments.Contains("/P \"***\""), "launch: password in extra keys masked in log");
                var dplan = Launcher.Build(pb, px, LaunchMode.Designer, platforms);
                Check(!dplan.Arguments.Contains("/Execute"), "launch: no /Execute for designer");
                var oplan = Launcher.Build(pb, px, LaunchMode.Enterprise, platforms, new LaunchOverrides("/C test", null, true, ""));
                Check(oplan.Arguments.EndsWith("/C test") && !oplan.Arguments.Contains("/UC") && !oplan.Arguments.Contains("/Execute") && oplan.RunAsAdmin,
                    "launch with one-off parameters");
                px.ExtraArgs = ""; px.ExternalProcessing = ""; px.ExePath = p.ThinExe;
                var eplan = Launcher.Build(pb, px, LaunchMode.Enterprise, platforms);
                var edplan = Launcher.Build(pb, px, LaunchMode.Designer, platforms);
                Check(eplan.Exe == p.ThinExe && edplan.Exe == p.ThickExe, $"explicit exe: {Path.GetFileName(eplan.Exe)} / designer {Path.GetFileName(edplan.Exe)}");
                var line = LaunchParams.Append(LaunchParams.Append("", "/UC", "12 3"), "/DisableStartupMessages", null);
                Check(line == "/UC \"12 3\" /DisableStartupMessages", "params append: " + line);
                var rep = LaunchParams.Append(LaunchParams.Append(LaunchParams.Append("/L ru /UC 1", "/L", "re"), "/L", "we"), "/UseHwLicenses-", null);
                rep = LaunchParams.Append(rep, "/UseHwLicenses+", null);
                Check(rep == "/L we /UC 1 /UseHwLicenses+", "params: same key replaced, not duplicated: " + rep);
                Check(LaunchParams.Append("/LogUI /L ru", "/L", "en") == "/LogUI /L en", "params: /L does not touch /LogUI");
                Check(NetShares.IsServerOnly(@"\\10.0.0.235", out var h1) && h1 == "10.0.0.235" && NetShares.IsServerOnly(@"\\srv\", out _) && !NetShares.IsServerOnly(@"\\srv\share", out _) && !NetShares.IsServerOnly(@"C:\x", out _), "server-only UNC detection");
                try { var sh = NetShares.List("127.0.0.1", TimeSpan.FromSeconds(10)); Check(sh.All(s => !s.Name.EndsWith('$')), $"share list of this PC: {sh.Count} ({string.Join(", ", sh.Select(s => s.Name))})"); }
                catch (Exception ex) { Check(false, "share list of this PC: " + ex.Message); }
                var parts = LaunchParams.Split("/ConfigurationRepositoryF \"\\\\srv\\repo x\" /N user /DisableSplash");
                Check(parts.Count == 3 && parts[0] == "/ConfigurationRepositoryF \"\\\\srv\\repo x\"", "params split: " + string.Join(" | ", parts));
                var cx = new BaseExtras();
                var ord = Launcher.Build(pb, cx, LaunchMode.Enterprise, platforms, new LaunchOverrides { Client = ClientKind.Thick, ThickMode = ThickMode.Ordinary });
                Check(ord.Exe == p.ThickExe && ord.Arguments.Contains("/RunModeOrdinaryApplication"), "launch: thick ordinary (ОП)");
                var man = Launcher.Build(pb, cx, LaunchMode.Enterprise, platforms, new LaunchOverrides { Client = ClientKind.Thick, ThickMode = ThickMode.Managed });
                Check(man.Arguments.Contains("/RunModeManagedApplication") && !man.Arguments.Contains("Ordinary"), "launch: thick managed (УП)");
                var thin = Launcher.Build(pb, cx, LaunchMode.Enterprise, platforms, new LaunchOverrides { Client = ClientKind.Thin });
                Check(thin.Exe == p.ThinExe && !thin.Arguments.Contains("RunMode"), "launch: thin client override");
                var dsg = Launcher.Build(pb, new BaseExtras { ThickMode = ThickMode.Ordinary }, LaunchMode.Designer, platforms);
                Check(!dsg.Arguments.Contains("RunMode"), "designer: no run mode keys");
                var auth = Launcher.Build(pb, new BaseExtras { UseEnterpriseLogin = true, EnterpriseUser = "stored" }, LaunchMode.Enterprise, platforms, new LaunchOverrides { User = "Иванов", Password = "p w" });
                Check(auth.Arguments.Contains("/N \"Иванов\" /P \"p w\"") && !auth.Arguments.Contains("stored") && auth.SafeArguments.Contains("/P \"***\"") && !auth.SafeArguments.Contains("p w"), "launch with one-off login, password masked in log");
                var adm = Launcher.Build(pb, cx, LaunchMode.Enterprise, platforms, new LaunchOverrides(RunAsAdmin: true));
                Check(adm.RunAsAdmin, "launch as administrator");
                Launcher.AllowOrdinary = false;
                var ordOff = Launcher.Build(pb, new BaseExtras { ThickMode = ThickMode.Ordinary }, LaunchMode.Enterprise, platforms, new LaunchOverrides { Client = ClientKind.Thick });
                Launcher.AllowOrdinary = true;
                Check(!ordOff.Arguments.Contains("RunModeOrdinary"), "ordinary mode switched off: key not added");
                try { Launcher.Build(pb, cx, LaunchMode.Enterprise, platforms, new LaunchOverrides { Client = ClientKind.Web }); Check(false, "web client refused for a file base"); }
                catch (LaunchException) { Check(true, "web client refused for a file base"); }
                var ws = new IniSection("W"); ws.Set("Connect", "ws=\"https://srv/base\";");
                var wplan = Launcher.Build(new InfoBase(ws, "memory", false), cx, LaunchMode.Enterprise, platforms, new LaunchOverrides { Client = ClientKind.Web });
                Check(wplan.Exe == "https://srv/base" && wplan.Arguments == "", "web client opens the URL: " + wplan.Exe);
            }

            // 14. Windows autostart (on a test key, the real Run key is not touched)
            {
                const string testKey = @"Software\StartManagerSelfTest\Run";
                var exe = @"C:\Tools\SM\StartManager.exe";
                try
                {
                    Autostart.Set(AutostartMode.Tray, testKey, exe);
                    Check(Autostart.Current(testKey) == "\"" + exe + "\" --tray" && Autostart.GetMode(testKey, exe) == AutostartMode.Tray, "autostart to tray: " + Autostart.Current(testKey));
                    Autostart.Set(AutostartMode.Window, testKey, exe);
                    Check(Autostart.Current(testKey) == "\"" + exe + "\"" && Autostart.GetMode(testKey, exe) == AutostartMode.Window, "autostart with window: " + Autostart.Current(testKey));
                    Check(Autostart.GetMode(testKey, @"D:\Other\StartManager.exe") == AutostartMode.Off, "autostart of another copy is not ours");
                    Autostart.Set(AutostartMode.Off, testKey, exe);
                    Check(Autostart.Current(testKey) == null && Autostart.GetMode(testKey, exe) == AutostartMode.Off, "autostart off");
                    Autostart.Set(AutostartMode.Off, testKey, exe);
                    Check(true, "autostart off twice is fine");
                }
                catch (Exception ex) { Check(false, "autostart: " + ex.Message); }
                finally { try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\StartManagerSelfTest", false); } catch { } }
            }

            // 13. Default build per line, manual platforms
            {
                Platform P(string v, bool manual = false) => new() { Version = Version.Parse(v), BinDir = @"C:\nope\" + v, Arch = Arch.X64, Manual = manual };
                var fakePlats = new List<Platform> { P("8.5.4.2072"), P("8.5.1.1150"), P("8.5.1.1343"), P("8.3.27.2214") };
                var keep = PlatformRegistry.LineDefaults;
                try
                {
                    PlatformRegistry.LineDefaults = new();
                    Check(PlatformRegistry.Resolve(fakePlats, "8.5", Arch.Auto, false)?.Version.ToString() == "8.5.4.2072", "no default: 8.5 → newest 8.5.4");
                    PlatformRegistry.LineDefaults = new() { ["8.5"] = "8.5.1.1150" };
                    Check(PlatformRegistry.Resolve(fakePlats, "8.5", Arch.Auto, false)?.Version.ToString() == "8.5.1.1150", "line default: 8.5 → 8.5.1.1150");
                    Check(PlatformRegistry.Resolve(fakePlats, "", Arch.Auto, false)?.Version.ToString() == "8.5.1.1150", "line default: no version → 8.5.1.1150");
                    Check(PlatformRegistry.Resolve(fakePlats, "8.5.4", Arch.Auto, false)?.Version.ToString() == "8.5.4.2072", "exact mask 8.5.4 ignores line default");
                    Check(PlatformRegistry.Resolve(fakePlats, "8.3", Arch.Auto, false)?.Version.ToString() == "8.3.27.2214", "other line unaffected");
                    PlatformRegistry.LineDefaults = new() { ["8.5"] = "8.5.9" };
                    Check(PlatformRegistry.Resolve(fakePlats, "8.5", Arch.Auto, false)?.Version.ToString() == "8.5.4.2072", "missing default build falls back to newest");
                }
                finally { PlatformRegistry.LineDefaults = keep; }

                var manDir = Path.Combine(root, "manual", "8.5.1.1150", "bin");
                Directory.CreateDirectory(manDir);
                File.Copy(p.ThinExe, Path.Combine(manDir, "1cv8c.exe"));
                var ms = AppSettings.Load(Path.Combine(root, "manual", "settings.json"));
                ms.ManualPlatforms.Add(Path.Combine(manDir, "1cv8c.exe"));
                ms.ManualPlatforms.Add(Path.Combine(root, "nowhere", "1cv8.exe"));
                var withManual = PlatformRegistry.Discover(ms);
                var mp = withManual.FirstOrDefault(x => x.Manual);
                Check(mp != null && mp.BinDir == manDir && mp.HasThin && !mp.HasThick && withManual.Count(x => x.Manual) == 1,
                    $"manual platform added: {mp} in {mp?.BinDir} (missing file skipped)");
                PlatformRegistry.LineDefaults = keep;
            }

            // 12. Groups (folders) in ibases.v8i are sections without Connect=
            {
                var gDir = Path.Combine(root, "groups");
                Directory.CreateDirectory(gDir);
                var gv8i = Path.Combine(gDir, "ibases.v8i");
                File.WriteAllText(gv8i,
                    "[MICROTRON]\r\nID=11111111-1111-1111-1111-111111111111\r\nOrderInList=1\r\nFolder=/\r\nOrderInTree=1\r\nExternal=0\r\n" +
                    "[Архив]\r\nID=22222222-2222-2222-2222-222222222222\r\nFolder=/MICROTRON\r\nExternal=0\r\n" +
                    "[Пустая]\r\nID=33333333-3333-3333-3333-333333333333\r\nFolder=/\r\nExternal=0\r\n" +
                    "[MT база]\r\nConnect=Srvr=\"srv\";Ref=\"mt\";\r\nID=44444444-4444-4444-4444-444444444444\r\nFolder=/MICROTRON\r\nExternal=0\r\n" +
                    "[Корневая]\r\nConnect=File=\"C:\\x\";\r\nID=55555555-5555-5555-5555-555555555555\r\nFolder=/\r\nExternal=0\r\n",
                    new System.Text.UTF8Encoding(true));
                var gs = new InfoBaseStore(gv8i);
                gs.Load();
                var folders = gs.AllFolders().ToList();
                Check(gs.Bases.Count == 2 && gs.Bases.All(q => q.Name is "MT база" or "Корневая"), $"groups are not bases ({gs.Bases.Count}: {string.Join(", ", gs.Bases.Select(q => q.Name))})");
                Check(folders.Contains("/MICROTRON") && folders.Contains("/MICROTRON/Архив") && folders.Contains("/Пустая"), "group folders incl. nested/empty: " + string.Join(", ", folders));
                gs.Save();
                Check(File.ReadAllText(gv8i).Contains("[Пустая]"), "group sections kept on save");
                var gst = AppSettings.Load(Path.Combine(gDir, "settings.json"));
                var snap = ListBackup.Create(gv8i, gst, auto: false);
                Check(snap.BaseCount == 2, $"list copy counts bases only ({snap.BaseCount})");
                var other = Path.Combine(gDir, "other.v8i");
                File.WriteAllText(other, "[Своя]\r\nConnect=File=\"C:\\y\";\r\nID=66666666-6666-6666-6666-666666666666\r\nFolder=/\r\n", new System.Text.UTF8Encoding(true));
                int addedG = ListBackup.Restore(File.ReadAllText(gv8i), new(), other, gst, replace: false);
                var os = new InfoBaseStore(other); os.Load();
                Check(addedG == 2 && os.Bases.Count == 3 && os.Groups.Count == 3, $"merge brings groups, counts bases ({addedG}, bases {os.Bases.Count}, groups {os.Groups.Count})");
            }
        }
        catch (Exception ex) { Check(false, "unexpected: " + ex); }
        finally
        {
            Log(fails == 0 ? "ALL PASSED" : $"FAILED: {fails}");
            try { Directory.Delete(root, true); } catch { }
            // 1C creates cache folders for the throwaway base — remove only those that appeared during the test.
            foreach (var c in CacheCleaner.Find(false, withSize: false).Where(c => !cachesBefore.Contains(c.Path)))
                try { Directory.Delete(c.Path, true); } catch { }
        }
    }
}
