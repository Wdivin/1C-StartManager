using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Off-screen rendering of forms to PNG (the forms are never shown or activated).
/// Used by "--render &lt;dir&gt;" to check layouts without disturbing the desktop.
/// </summary>
public static class UiRender
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    static void ForceHandles(Control c)
    {
        _ = c.Handle;
        foreach (Control k in c.Controls) ForceHandles(k);
    }

    internal static void ForceLayout(Form f) { ForceHandles(f); f.PerformLayout(); Application.DoEvents(); }

    public static void Save(Form f, string path)
    {
        ForceHandles(f);
        f.PerformLayout();
        Application.DoEvents();
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>Main window on a throwaway demo list in temp (real list and settings untouched).</summary>
    public static void RenderMain(string dir, bool live = false)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "sm_render_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            string Db(string name, int kb)
            {
                var d = Path.Combine(tmp, name);
                Directory.CreateDirectory(d);
                using (var fs = File.Create(Path.Combine(d, "1Cv8.1CD"))) fs.SetLength(kb * 1024L);
                return d;
            }
            var v8i = Path.Combine(tmp, "ibases.v8i");
            var sb = new System.Text.StringBuilder();
            int id = 0;
            string Id() => $"00000000-0000-0000-0000-{++id:000000000000}";
            void Group(string name, string folder) => sb.Append($"[{name}]\r\nID={Id()}\r\nFolder={folder}\r\nExternal=0\r\n");
            void Base(string name, string connect, string folder, string ver = "8.3") =>
                sb.Append($"[{name}]\r\nConnect={connect}\r\nID={Id()}\r\nFolder={folder}\r\nVersion={ver}\r\nExternal=0\r\nApp=Auto\r\n");
            Group("MICROTRON", "/"); Group("Money", "/"); Group("Клиенты", "/"); Group("Типовые", "/");
            Base("MT TEST", "Srvr=\"srv-1c\";Ref=\"mt_test\";", "/MICROTRON");
            Base("MT Рабочая", "Srvr=\"srv-1c\";Ref=\"mt\";", "/MICROTRON");
            Base("Бухгалтерия 3.0", $"File=\"{Db("buh", 31200)}\";", "/Типовые", "8.3.27");
            Base("ЗУП 3.1", $"File=\"{Db("zup", 12_800)}\";", "/Типовые", "");
            Base("1C-OpenRouter [06.10.2025]", "File=\"Z:\\nope\\base\";", "/");
            Base("Demo_DT", $"File=\"{Db("demo", 50893)}\";", "/");
            Base("HTTP-Connector [08.05.2025]", $"File=\"{Db("http", 3707)}\";", "/");
            Base("MICROTRON - BackUp", "Srvr=\"srv-1c\";Ref=\"mt_bk\";", "/");
            Base("N", $"File=\"{Db("n", 27_000)}\";", "/", "8.5");
            Base("TEST FOR MT", "Srvr=\"srv-1c\";Ref=\"test_mt\";", "/");
            Base("Портал", "ws=\"https://example.local/portal\";", "/");
            File.WriteAllText(v8i, sb.ToString(), new System.Text.UTF8Encoding(true));

            var st = AppSettings.Load(Path.Combine(tmp, "settings.json"));
            var store = new InfoBaseStore(v8i);
            store.Load();
            BaseExtras X(string name) => st.For(store.Bases.First(b => b.Name == name).Id);
            X("MT TEST").Favorite = true; X("MT TEST").LastLaunch = DateTime.Now.AddHours(-2); X("MT TEST").Arch = Arch.X64;
            X("Demo_DT").Favorite = true; X("Demo_DT").LastLaunch = DateTime.Now.AddDays(-1);
            X("N").LastLaunch = DateTime.Now.AddDays(-15);
            X("HTTP-Connector [08.05.2025]").LastLaunch = new DateTime(2025, 5, 12);
            st.ShowRecent = false; st.MinimizeToTrayOnClose = false;

            using var f = new MainForm(st, v8i, offscreen: true) { Size = new Size(980, 680), NoActivate = live };
            if (live)
            {
                // Real window, shown without focus for ~2 s, captured with PrintWindow (works even if covered), then closed.
                f.StartPosition = FormStartPosition.Manual;
                var wa = Screen.PrimaryScreen!.WorkingArea;
                f.Location = new Point(wa.Right - f.Width - 20, wa.Top + 20);
                f.Show();
                f.DemoSelect("MT TEST", "/Типовые");
                foreach (var w in new[] { 760, 1150, 840, 1060, 980 })
                {
                    f.Width = w; f.Left = wa.Right - w - 20;
                    for (int i = 0; i < 8; i++) { Application.DoEvents(); Thread.Sleep(25); }
                }
                var until = DateTime.Now.AddSeconds(2);
                while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(30); }
                using var bmp = new Bitmap(f.Width, f.Height);
                using (var g = Graphics.FromImage(bmp)) { var hdc = g.GetHdc(); PrintWindow(f.Handle, hdc, 2); g.ReleaseHdc(hdc); }
                bmp.Save(Path.Combine(dir, "main_live.png"), System.Drawing.Imaging.ImageFormat.Png);
                f.DemoLaunchMenu(true);
                for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(30); }
                using (var mb = new Bitmap(560, 380))
                {
                    using (var g = Graphics.FromImage(mb)) g.CopyFromScreen(f.Left, f.Top, 0, 0, mb.Size);
                    mb.Save(Path.Combine(dir, "launch_menu.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                f.DemoLaunchMenu(false);
                VersionDropDown(dir, wa);
                using (var pf = new PlatformsForm(st))
                {
                    pf.StartPosition = FormStartPosition.Manual; pf.Location = new Point(wa.Right - 980, wa.Top + 40);
                    pf.Show();
                    for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(30); }
                    using var pb = new Bitmap(pf.Width, pf.Height);
                    using (var g = Graphics.FromImage(pb)) { var hdc = g.GetHdc(); PrintWindow(pf.Handle, hdc, 2); g.ReleaseHdc(hdc); }
                    pb.Save(Path.Combine(dir, "platforms_live.png"), System.Drawing.Imaging.ImageFormat.Png);
                    pf.Close();
                }
                using (var sf = new SettingsForm(st, () => { }, () => { }, () => { }))
                {
                    sf.StartPosition = FormStartPosition.Manual; sf.Location = new Point(wa.Right - 820, wa.Top + 60);
                    sf.Show();
                    for (int k = 0; k < 4; k++)
                    {
                        sf.SelectPage(k);
                        for (int i = 0; i < 15; i++) { Application.DoEvents(); Thread.Sleep(30); }
                        using var sbm = new Bitmap(sf.Width, sf.Height);
                        using (var g = Graphics.FromImage(sbm)) { var hdc = g.GetHdc(); PrintWindow(sf.Handle, hdc, 2); g.ReleaseHdc(hdc); }
                        sbm.Save(Path.Combine(dir, $"settings_{k}.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    sf.Close();
                }
                f.ShowSearch("MT");
                for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(30); }
                using (var bmp2 = new Bitmap(f.Width, f.Height))
                {
                    using (var g = Graphics.FromImage(bmp2)) { var hdc = g.GetHdc(); PrintWindow(f.Handle, hdc, 2); g.ReleaseHdc(hdc); }
                    bmp2.Save(Path.Combine(dir, "main_live_search.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
                return;
            }
            f.DemoSelect("MT TEST", "/Типовые");
            Save(f, Path.Combine(dir, "main.png"));
            // Delete check: short window, scrolled down, delete a base near the bottom
            f.Height = 420;
            UiRender.ForceLayout(f);
            f.DemoSelect("TEST FOR MT", "/Типовые");
            f.DemoSelect("N", "/Типовые");
            var report = f.DemoDelete();
            File.WriteAllText(Path.Combine(dir, "delete_check.txt"), report);
            Save(f, Path.Combine(dir, "main_after_delete.png"));
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }

    sealed class QuietForm : Form { protected override bool ShowWithoutActivation => true; }

    /// <summary>The version list of a base, opened, on demo platforms; captured from the screen (the list is a popup).</summary>
    static void VersionDropDown(string dir, Rectangle wa)
    {
        Platform P(string v, Arch a = Arch.X64) => new() { Version = Version.Parse(v), BinDir = @"C:\nope\" + v, Arch = a };
        var demo = new List<Platform> { P("8.5.4.2072"), P("8.5.1.1343"), P("8.5.1.1150"), P("8.5.1.1150", Arch.X86), P("8.3.27.2214"), P("8.3.24.1342") };
        var keep = PlatformRegistry.LineDefaults;
        PlatformRegistry.LineDefaults = new() { ["8.5"] = "8.5.1.1150" };
        try
        {
            using var vf = new QuietForm { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Size = new Size(400, 40), Location = new Point(wa.Right - 560, wa.Top + 60), TopMost = true, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.75f) };
            var vc = new VersionCombo { Location = new Point(6, 6), Width = 380 };
            vf.Controls.Add(vc);
            vc.Fill(demo);
            vc.Text = "8.5";
            vf.Show();
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
            vc.DroppedDown = true;
            for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(30); }
            using var bmp = new Bitmap(560, 420);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(vf.Left, vf.Top, 0, 0, bmp.Size);
            bmp.Save(Path.Combine(dir, "version_dropdown.png"), System.Drawing.Imaging.ImageFormat.Png);
            vc.DroppedDown = false;
            vf.Close();
        }
        finally { PlatformRegistry.LineDefaults = keep; }
    }

    public static void RenderAll(string dir)
    {
        Directory.CreateDirectory(dir);
        RenderMain(dir);
        using (var pf = new PlatformsForm(AppSettings.Load()))
            Save(pf, Path.Combine(dir, "platforms.png"));
        {
            var ist = new InfoBaseStore(); ist.Load();
            var ib = ist.Bases.FirstOrDefault(q => q.IsServer) ?? ist.Bases.FirstOrDefault();
            if (ib != null) using (var inf = new BaseInfoForm(ib, new BaseExtras { LastLaunch = DateTime.Now }, PlatformRegistry.Discover(AppSettings.Load()))) Save(inf, Path.Combine(dir, "base_info.png"));
        }
        using (var sf = new FolderPicker.ShareListForm("10.0.0.235", new() { new("1C_Repo", "Хранилища конфигураций"), new("Backup", "") }))
            Save(sf, Path.Combine(dir, "shares.png"));
        var settings = AppSettings.Load();
        var store = new InfoBaseStore();
        store.Load();
        var platforms = PlatformRegistry.Discover(settings);
        var b = store.Bases.FirstOrDefault(x => x.IsServer) ?? store.Bases.FirstOrDefault();

        // Work on copies: nothing here is saved.
        var x = b != null ? Clone(settings.For(b.Id)) : new BaseExtras();
        x.ExtraArgs = x.ExtraArgs.Length > 0 ? x.ExtraArgs : "/UC 123 /DisableStartupMessages";
        using (var f = new BaseEditForm(store, b, x, platforms, null, settings.BackupScripts, settings))
            f.RenderPages(dir, "props");

        using (var f = new LaunchParamsForm(settings, b?.Name ?? "База", x.ExtraArgs, launchMode: false))
            Save(f, Path.Combine(dir, "params_edit.png"));
        using (var f = new LaunchParamsForm(settings, b?.Name ?? "База", x.ExtraArgs, launchMode: true, platforms, x))
            Save(f, Path.Combine(dir, "params_launch.png"));
        using (var f = new ListBackupForm(store, settings))
            Save(f, Path.Combine(dir, "list_copies.png"));
    }

    static BaseExtras Clone(BaseExtras x) =>
        System.Text.Json.JsonSerializer.Deserialize<BaseExtras>(System.Text.Json.JsonSerializer.Serialize(x, AppSettings.JsonOptions), AppSettings.JsonOptions)!;
}
