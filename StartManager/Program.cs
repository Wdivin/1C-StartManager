using StartManager.Core;
using StartManager.UI;

namespace StartManager;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
        {
            var report = Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath())!, "selftest.txt");
            var legacy = LegacyImport.FindDefault();
            SelfTest.Run(report, legacy == null ? null : Path.Combine(Path.GetDirectoryName(legacy)!, "BackupScripts"));
            return;
        }
        if (args.Length > 1 && args[0] == "--render-live")
        {
            ApplicationConfiguration.Initialize();
            Directory.CreateDirectory(args[1]);
            UiRender.RenderMain(args[1], live: true);
            return;
        }
        if (args.Length > 1 && args[0] == "--render")
        {
            ApplicationConfiguration.Initialize();
            UiRender.RenderAll(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] is "--check-update" or "--self-update-test")
        {
            // Headless: report what the updater sees. --self-update-test pretends to be version 0.0.0
            // and really replaces this exe (only for testing a throwaway copy).
            var report = Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath())!, "update.txt");
            var lines = new List<string> { $"current {Updater.CurrentText}, asset {Updater.AssetForThisExe()}" };
            try
            {
                bool test = args[0] == "--self-update-test";
                var u = Updater.CheckAsync(default, test ? (new Version(0, 0, 0, 0), false) : null).GetAwaiter().GetResult();
                lines.Add(u == null ? "no update" : $"update {u.Tag} {u.AssetName} {u.Size} {u.DownloadUrl}");
                if (test && u != null)
                {
                    var exe = Updater.DownloadAndReplaceAsync(u).GetAwaiter().GetResult();
                    lines.Add($"replaced {exe} ({new FileInfo(exe).Length} bytes), old kept: {File.Exists(exe + ".old")}");
                }
            }
            catch (Exception ex) { lines.Add("ERROR " + ex.Message); }
            File.WriteAllLines(report, lines);
            return;
        }
        if (args.Length > 0 && args[0] == "--dry-run")
        {
            // Diagnostics: write what would be launched for every base, without starting anything.
            var s = AppSettings.Load();
            var store = new InfoBaseStore();
            store.Load();
            var platforms = PlatformRegistry.Discover(s);
            var lines = new List<string> { "Platforms:" };
            lines.AddRange(platforms.Select(p => $"  {p}  {p.BinDir}"));
            lines.Add($"Bases from {store.UserFile}:");
            foreach (var b in store.Bases)
                foreach (var mode in new[] { LaunchMode.Enterprise, LaunchMode.Designer })
                {
                    try
                    {
                        var plan = Launcher.Build(b, s.For(b.Id), mode, platforms);
                        lines.Add($"  [{b.Name}] {mode}: \"{plan.Exe}\" {plan.SafeArguments}");
                    }
                    catch (LaunchException ex) { lines.Add($"  [{b.Name}] {mode}: ERROR {ex.Message.Replace('\n', ' ')}"); }
                }
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(s.FilePath)!, "dry-run.txt"), lines);
            return;
        }

        // Single instance: a second start just brings the existing window up.
        // After an update the old copy may still be closing: wait for it instead of exiting.
        bool afterUpdate = args.Contains("--after-update");
        using var mutex = new Mutex(false, "1C-StartManager-NG-" + Environment.UserName);
        bool first;
        try { first = mutex.WaitOne(afterUpdate ? 20_000 : 0); } catch (AbandonedMutexException) { first = true; }
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "1C-StartManager-NG-Show-" + Environment.UserName);
        if (!first)
        {
            signal.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        Updater.CleanupOld();
        var settings = AppSettings.Load();
        var form = new MainForm(settings) { StartInTray = args.Contains("--tray") };

        var listener = new Thread(() =>
        {
            while (true)
            {
                signal.WaitOne();
                try { form.BeginInvoke(form.BringToFront2); } catch { return; }
            }
        }) { IsBackground = true };
        listener.Start();

        Application.Run(form);
    }
}
