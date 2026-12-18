using StartManager.Core;

namespace StartManager.UI;

/// <summary>"Настройки программы": sections on the left, the chosen page on the right (like StartManager 1.4).</summary>
public sealed class SettingsForm : Form
{
    readonly AppSettings _s;

    // Общее
    readonly ComboBox _afterLaunch = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    readonly CheckBox _autostart = new() { Text = "Запускать StartManager вместе с Windows", AutoSize = true };
    readonly CheckBox _autostartTray = new() { Text = "Сразу свернуть в трей", AutoSize = true };
    readonly CheckBox _trayClose = new() { Text = "по кнопке закрытия окна", AutoSize = true };
    readonly CheckBox _trayMin = new() { Text = "при сворачивании окна", AutoSize = true };
    readonly CheckBox _trayEsc = new() { Text = "при нажатии клавиши Esc", AutoSize = true };
    // Информационные базы
    readonly CheckBox _listAuto = new() { Text = "Автоматически сохранять копию списка баз при изменениях", AutoSize = true };
    readonly NumericUpDown _listKeep = new() { Minimum = 1, Maximum = 1000, Width = 70 };
    // Запуск 1С
    readonly CheckBox _ordinary = new() { Text = "Использовать режим обычного приложения (толстый клиент)", AutoSize = true };
    // Обновление
    readonly CheckBox _updates = new() { Text = "Проверять обновления при запуске", AutoSize = true };

    readonly AutostartMode _autostartWas;
    readonly ListBox _nav = new()
    {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false,
        BackColor = Theme.Surface,
    };
    readonly Panel _host = new() { Dock = DockStyle.Fill, Padding = new Padding(22, 14, 18, 8), BackColor = Color.White };
    readonly List<(string Title, Control Page)> _pages = new();

    public SettingsForm(AppSettings s, Action showPlatforms, Action importLegacy, Action checkUpdates)
    {
        _s = s;
        Text = "Настройки программы";
        Font = new Font("Segoe UI", 9.75f);
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(780, 470);

        // ── Общее
        var p = Page("Общее");
        Section(p, "После запуска 1С");
        Row(p, "Действие после запуска базы:", _afterLaunch);
        Section(p, "Запуск вместе с Windows");
        Add(p, _autostart);
        Add(p, _autostartTray, indent: 2);
        Section(p, "Прятать окно StartManager в трей");
        Add(p, _trayClose);
        Add(p, _trayMin);
        Add(p, _trayEsc);

        // ── Информационные базы
        p = Page("Информационные базы");
        Section(p, "Резервные копии списка баз");
        Add(p, _listAuto);
        Row(p, "Хранить последних копий:", _listKeep, indent: 2);
        Hint(p, "Копии лежат в папке настроек (Data\\ListBackups). Восстановить: Сервис → Список баз → Копии списка.");
        Section(p, "Перенос");
        Add(p, Btn("Импорт из StartManager 1.4…", importLegacy));
        Hint(p, "Базы, избранное, пароли и параметры запуска из настроек старой программы.");

        // ── Запуск 1С
        p = Page("Запуск 1С");
        Section(p, "Платформы");
        Add(p, Btn("Установленные платформы…", showPlatforms));
        Hint(p, "Список версий, добавление исполняемого файла вручную, версия по умолчанию для линейки (например 8.5 → 8.5.1).");
        Section(p, "Режимы клиента");
        Add(p, _ordinary);
        Hint(p, "Снимите, если не работаете с конфигурациями на обычных формах: пункты про обычное приложение скроются из меню запуска и свойств баз.");

        // ── Обновление
        p = Page("Обновление");
        Section(p, "Обновление программы");
        Add(p, _updates);
        Add(p, Btn("Проверить сейчас", checkUpdates));
        Hint(p, "Новые версии берутся из релизов на GitHub (Wdivin/1C-StartManager).");

        // ── Сервис
        p = Page("Сервис");
        Section(p, "Файлы");
        Add(p, Btn("Открыть папку настроек", () =>
            System.Diagnostics.Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(_s.FilePath) + "\"")));
        Hint(p, _s.FilePath);

        // Layout: navigation | page, buttons at the bottom
        var navPanel = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = Theme.Surface, Padding = new Padding(0, 10, 0, 0) };
        navPanel.Controls.Add(_nav);
        var line = new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Theme.Line };
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Surface };
        var bottomLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Line };
        bottom.Controls.Add(bottomLine);
        var ok = new Button { Text = "Сохранить", DialogResult = DialogResult.OK, Size = new Size(110, 30) };
        var cancel = new Button { Text = "Отмена", DialogResult = DialogResult.Cancel, Size = new Size(110, 30) };
        bottom.Controls.Add(ok);
        bottom.Controls.Add(cancel);
        bottom.Layout += (_, _) =>
        {
            cancel.Location = new Point(bottom.ClientSize.Width - cancel.Width - 16, (bottom.ClientSize.Height - cancel.Height) / 2);
            ok.Location = new Point(cancel.Left - ok.Width - 8, cancel.Top);
        };
        Controls.Add(_host);
        Controls.Add(line);
        Controls.Add(navPanel);
        Controls.Add(bottom);
        AcceptButton = ok;
        CancelButton = cancel;

        _nav.ItemHeight = 34;
        foreach (var (title, _) in _pages) _nav.Items.Add(title);
        _nav.DrawItem += DrawNav;
        _nav.SelectedIndexChanged += (_, _) => ShowPage(_nav.SelectedIndex);

        // Values
        _afterLaunch.Items.AddRange(new object[] { "Ничего не делать", "Свернуть окно", "Спрятать в трей" });
        _afterLaunch.SelectedIndex = s.HideOnLaunch ? 2 : s.MinimizeOnLaunch ? 1 : 0;
        try { _autostartWas = Autostart.GetMode(); } catch { _autostartWas = AutostartMode.Off; }
        _autostart.Checked = _autostartWas != AutostartMode.Off;
        _autostartTray.Checked = _autostartWas != AutostartMode.Window;
        _autostartTray.Enabled = _autostart.Checked;
        _autostart.CheckedChanged += (_, _) => _autostartTray.Enabled = _autostart.Checked;
        _trayClose.Checked = s.MinimizeToTrayOnClose;
        _trayMin.Checked = s.TrayOnMinimize;
        _trayEsc.Checked = s.TrayOnEsc;
        _listAuto.Checked = s.ListAutoSave;
        _listKeep.Value = Math.Clamp(s.ListAutoKeep, 1, 1000);
        _listKeep.Enabled = _listAuto.Checked;
        _listAuto.CheckedChanged += (_, _) => _listKeep.Enabled = _listAuto.Checked;
        _ordinary.Checked = s.UseOrdinaryApp;
        _updates.Checked = s.CheckUpdates;

        _nav.SelectedIndex = 0;
        ok.Click += (_, _) => Apply();
    }

    /// <summary>For renders: open a page by number.</summary>
    internal void SelectPage(int i) => _nav.SelectedIndex = i;

    FlowLayoutPanel Page(string title)
    {
        var page = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Visible = false,
        };
        page.Controls.Add(new Label
        {
            Text = title.ToUpperInvariant(), AutoSize = true, ForeColor = Theme.Faint, Font = new Font(Font.FontFamily, 9f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 2),
        });
        _pages.Add((title, page));
        _host.Controls.Add(page);
        return page;
    }

    void ShowPage(int i)
    {
        for (int k = 0; k < _pages.Count; k++) _pages[k].Page.Visible = k == i;
        _nav.Invalidate();
    }

    void Section(Control page, string title) => page.Controls.Add(new Label
    {
        Text = title, AutoSize = true, ForeColor = Theme.Accent, Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold),
        Margin = new Padding(0, 14, 0, 4),
    });

    static void Add(Control page, Control c, int indent = 1)
    {
        c.Margin = new Padding(16 * indent, 3, 0, 3);
        page.Controls.Add(c);
    }

    static void Row(Control page, string label, Control field, int indent = 1)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(16 * indent, 3, 0, 3) };
        row.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 10, 0) });
        field.Margin = new Padding(0, 2, 0, 0);
        row.Controls.Add(field);
        page.Controls.Add(row);
    }

    void Hint(Control page, string text) => page.Controls.Add(new Label
    {
        Text = text, AutoSize = true, ForeColor = Theme.Dim, MaximumSize = new Size(500, 0), Font = new Font(Font.FontFamily, 9f),
        Margin = new Padding(16, 2, 0, 6),
    });

    static Button Btn(string text, Action a)
    {
        var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(230, 30), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 6, 0) };
        b.Click += (_, _) => a();
        return b;
    }

    void DrawNav(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var g = e.Graphics;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        bool sel = e.Index == _nav.SelectedIndex;
        using (var bg = new SolidBrush(sel ? Color.White : Theme.Surface)) g.FillRectangle(bg, e.Bounds);
        if (sel)
            using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top + 6, 3, e.Bounds.Height - 12);
        var r = new Rectangle(e.Bounds.Left + 18, e.Bounds.Top, e.Bounds.Width - 20, e.Bounds.Height);
        using var f = new Font(Font, sel ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, _pages[e.Index].Title, f, r, sel ? Theme.Strong : Theme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
    }

    void Apply()
    {
        _s.HideOnLaunch = _afterLaunch.SelectedIndex == 2;
        _s.MinimizeOnLaunch = _afterLaunch.SelectedIndex == 1;
        _s.MinimizeToTrayOnClose = _trayClose.Checked;
        _s.TrayOnMinimize = _trayMin.Checked;
        _s.TrayOnEsc = _trayEsc.Checked;
        _s.ListAutoSave = _listAuto.Checked;
        _s.ListAutoKeep = (int)_listKeep.Value;
        _s.UseOrdinaryApp = Launcher.AllowOrdinary = _ordinary.Checked;
        _s.CheckUpdates = _updates.Checked;
        var mode = !_autostart.Checked ? AutostartMode.Off : _autostartTray.Checked ? AutostartMode.Tray : AutostartMode.Window;
        if (mode != _autostartWas)
        {
            try { Autostart.Set(mode); }
            catch (Exception ex) { MessageBox.Show(this, "Не удалось изменить автозапуск:\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
