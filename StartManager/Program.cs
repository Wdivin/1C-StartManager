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
        if (args.Length > 1 && args[0] == "--render")
        {
            ApplicationConfiguration.Initialize();
            UiRender.RenderAll(args[1]);
            return;
        }
        if (args.Length > 0 && args[0] == "--dry-run")
        {
            // Diagnostics: write what would be launched for every base, without starting anything.
            var s = AppSettings.Load();
            var store = new InfoBaseStore();
            store.Load();
            var platforms = PlatformRegistry.Discover(s.ExtraPlatformRoots);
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
        using var mutex = new Mutex(true, "1C-StartManager-NG-" + Environment.UserName, out bool first);
        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "1C-StartManager-NG-Show-" + Environment.UserName);
        if (!first)
        {
            signal.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        var settings = AppSettings.Load();
        var form = new MainForm(settings);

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
