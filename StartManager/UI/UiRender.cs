using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Off-screen rendering of forms to PNG (the forms are never shown or activated).
/// Used by "--render &lt;dir&gt;" to check layouts without disturbing the desktop.
/// </summary>
public static class UiRender
{
    static void ForceHandles(Control c)
    {
        _ = c.Handle;
        foreach (Control k in c.Controls) ForceHandles(k);
    }

    public static void Save(Form f, string path)
    {
        ForceHandles(f);
        f.PerformLayout();
        Application.DoEvents();
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    public static void RenderAll(string dir)
    {
        Directory.CreateDirectory(dir);
        var settings = AppSettings.Load();
        var store = new InfoBaseStore();
        store.Load();
        var platforms = PlatformRegistry.Discover(settings.ExtraPlatformRoots);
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
