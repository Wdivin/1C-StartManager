using System.Diagnostics;
using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Installed platforms as a table, hand-added executables (for unregistered platforms),
/// and the default build per line ("8.5" → 8.5.1.1150 instead of the newest test build).
/// </summary>
public sealed class PlatformsForm : Form
{
    readonly AppSettings _settings;
    readonly List<string> _manual;
    readonly Dictionary<string, string> _defaults;
    readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable, BorderStyle = BorderStyle.FixedSingle,
    };
    readonly TableLayoutPanel _defaultsTable = new()
    {
        Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Padding = new Padding(0, 4, 0, 0),
    };
    readonly Button _remove = new() { Text = "Убрать", AutoSize = true, Enabled = false };
    readonly Button _open = new() { Text = "Открыть папку", AutoSize = true, Enabled = false };
    List<Platform> _platforms = new();

    public bool Changed { get; private set; }

    public PlatformsForm(AppSettings settings)
    {
        _settings = settings;
        _manual = new List<string>(settings.ManualPlatforms);
        _defaults = new Dictionary<string, string>(settings.PlatformDefaults);

        Text = "Платформы 1С:Предприятия";
        Font = new Font("Segoe UI", 9.75f);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(940, 560);
        MinimumSize = new Size(640, 420);
        Padding = new Padding(14);

        _list.Columns.Add("Версия", 110);
        _list.Columns.Add("Разрядность", 90);
        _list.Columns.Add("Клиенты", 95);
        _list.Columns.Add("Папка", 330);
        _list.Columns.Add("Источник", 130);

        var add = new Button { Text = "Добавить вручную…", AutoSize = true };
        add.Click += (_, _) => AddManual();
        _remove.Click += (_, _) => RemoveManual();
        _open.Click += (_, _) => { if (SelectedDir is { } d && Directory.Exists(d)) Process.Start("explorer.exe", "\"" + d + "\""); };
        var side = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(10, 0, 0, 0) };
        side.Controls.AddRange(new Control[] { add, _remove, _open });
        foreach (Control c in side.Controls) c.MinimumSize = new Size(150, 0);

        var listCaption = new Label { Text = "Найденные и добавленные платформы", Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Accent, Font = new Font(Font, FontStyle.Bold), Padding = new Padding(0, 0, 0, 6) };
        var listPanel = new Panel { Dock = DockStyle.Fill };
        listPanel.Controls.Add(_list);
        listPanel.Controls.Add(side);
        listPanel.Controls.Add(listCaption);

        var defCaption = new Label { Text = "Версия по умолчанию для линейки", Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Accent, Font = new Font(Font, FontStyle.Bold), Padding = new Padding(0, 14, 0, 2) };
        var defHint = new Label
        {
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.Dim, MaximumSize = new Size(820, 0), Padding = new Padding(0, 0, 0, 4),
            Text = "Для баз, где указана только линейка (например «8.5») или версия не указана. Базы с точной версией (8.5.4…) запускаются на ней.",
        };
        _defaultsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        _defaultsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 320));
        _defaultsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var bottom = new Panel { Dock = DockStyle.Bottom, AutoSize = true };
        bottom.Controls.Add(_defaultsTable);
        bottom.Controls.Add(defHint);
        bottom.Controls.Add(defCaption);

        var ok = new Button { Text = "Сохранить", AutoSize = true, MinimumSize = new Size(110, 0), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Отмена", AutoSize = true, MinimumSize = new Size(110, 0), DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        ok.Click += (_, _) => Apply();
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(listPanel);
        Controls.Add(bottom);
        Controls.Add(buttons);

        _list.SelectedIndexChanged += (_, _) =>
        {
            _remove.Enabled = _list.SelectedItems.Count > 0 && _list.SelectedItems[0].Tag is string;
            _open.Enabled = SelectedDir != null;
        };
        _list.Resize += (_, _) => _list.Columns[3].Width = Math.Max(150, _list.ClientSize.Width - 110 - 90 - 95 - 130 - 4);
        Fill();
    }

    string? SelectedDir => _list.SelectedItems.Count == 0 ? null : _list.SelectedItems[0].Tag switch
    {
        Platform p => p.BinDir,
        string exe => Path.GetDirectoryName(exe),
        _ => null,
    };

    void Fill()
    {
        var probe = new AppSettings { ExtraPlatformRoots = _settings.ExtraPlatformRoots, ManualPlatforms = _manual, PlatformDefaults = _defaults };
        var keepDefaults = PlatformRegistry.LineDefaults;
        _platforms = PlatformRegistry.Discover(probe);
        PlatformRegistry.LineDefaults = keepDefaults; // only Apply() changes what launches use

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var p in _platforms)
        {
            var manualExe = p.Manual ? _manual.FirstOrDefault(m => string.Equals(Path.GetDirectoryName(m), p.BinDir, StringComparison.OrdinalIgnoreCase)) : null;
            var it = new ListViewItem(new[]
            {
                p.Version.ToString(), p.Arch == Arch.X86 ? "x86" : "x64",
                string.Join(" ", new[] { p.HasThick ? "1cv8" : null, p.HasThin ? "1cv8c" : null }.Where(s => s != null)),
                p.BinDir, p.Manual ? "добавлена вручную" : "установлена",
            }) { Tag = (object?)manualExe ?? p };
            if (p.Manual) it.ForeColor = Theme.Accent;
            _list.Items.Add(it);
        }
        foreach (var m in _manual.Where(m => !File.Exists(m)))
            _list.Items.Add(new ListViewItem(new[] { "?", "", "", Path.GetDirectoryName(m) ?? m, "файл не найден" }) { Tag = m, ForeColor = Theme.Error });
        _list.EndUpdate();
        FillDefaults();
    }

    void FillDefaults()
    {
        _defaultsTable.SuspendLayout();
        _defaultsTable.Controls.Clear();
        _defaultsTable.RowStyles.Clear();
        var lines = _platforms.GroupBy(p => p.Line).OrderByDescending(g => g.First().Version).ToList();
        if (lines.Count == 0)
            _defaultsTable.Controls.Add(new Label { Text = "Платформы не найдены.", AutoSize = true, ForeColor = Theme.Dim }, 0, 0);
        int row = 0;
        foreach (var g in lines)
        {
            var versions = g.Select(p => p.Version).Distinct().OrderByDescending(v => v).ToList();
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300, Tag = g.Key };
            combo.Items.Add($"Новейшая ({versions[0]})");
            foreach (var v in versions) combo.Items.Add(v.ToString());
            combo.SelectedIndex = _defaults.TryGetValue(g.Key, out var dv) && combo.Items.IndexOf(dv) is > 0 and var i ? i : 0;
            combo.SelectedIndexChanged += (_, _) =>
            {
                if (combo.SelectedIndex <= 0) _defaults.Remove((string)combo.Tag!);
                else _defaults[(string)combo.Tag!] = (string)combo.SelectedItem!;
            };
            var note = new Label { AutoSize = true, ForeColor = Theme.Dim, Anchor = AnchorStyles.Left, Text = versions.Count > 1 ? $"установлено версий: {versions.Count}" : "" };
            _defaultsTable.Controls.Add(new Label { Text = "Платформа " + g.Key, AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font(Font, FontStyle.Bold) }, 0, row);
            _defaultsTable.Controls.Add(combo, 1, row);
            _defaultsTable.Controls.Add(note, 2, row);
            row++;
        }
        // Defaults for lines that are no longer installed are kept but not shown.
        _defaultsTable.ResumeLayout();
    }

    void AddManual()
    {
        using var d = new OpenFileDialog
        {
            Title = "Исполняемый файл платформы 1С",
            Filter = "Платформа 1С (1cv8.exe; 1cv8c.exe)|1cv8.exe;1cv8c.exe|Все программы (*.exe)|*.exe",
        };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var exe = d.FileName;
        var dir = Path.GetDirectoryName(exe)!;
        if (_platforms.Any(p => string.Equals(p.BinDir.TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Эта платформа уже есть в списке.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _manual.Add(exe);
        Fill();
    }

    void RemoveManual()
    {
        if (_list.SelectedItems.Count == 0 || _list.SelectedItems[0].Tag is not string exe) return;
        _manual.RemoveAll(m => string.Equals(m, exe, StringComparison.OrdinalIgnoreCase));
        Fill();
    }

    void Apply()
    {
        Changed = !_manual.SequenceEqual(_settings.ManualPlatforms)
                  || _defaults.Count != _settings.PlatformDefaults.Count
                  || _defaults.Any(kv => !_settings.PlatformDefaults.TryGetValue(kv.Key, out var v) || v != kv.Value);
        _settings.ManualPlatforms = _manual;
        _settings.PlatformDefaults = _defaults;
    }
}
