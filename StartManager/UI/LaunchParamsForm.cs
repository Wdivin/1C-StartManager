using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Builder for extra command line keys. Used from the base properties (edit mode) and as
/// "Запуск с параметрами" (launch mode: one-off keys, admin, external processor, version).
/// </summary>
public sealed class LaunchParamsForm : Form
{
    readonly AppSettings _settings;
    readonly bool _launchMode;
    readonly TextBox _line = new() { Dock = DockStyle.Fill };
    readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };
    readonly Label _hint = new() { Dock = DockStyle.Bottom, Height = 40, ForeColor = SystemColors.GrayText, Padding = new Padding(2, 4, 2, 0) };
    readonly RadioButton _rbEnt = new() { Text = "1С:Предприятие", AutoSize = true, Checked = true };
    readonly RadioButton _rbCfg = new() { Text = "Конфигуратор", AutoSize = true };
    readonly CheckBox _admin = new() { Text = "Запустить от имени администратора", AutoSize = true };
    readonly CheckBox _useEpf = new() { Text = "Запустить обработку:", AutoSize = true };
    readonly TextBox _epf = new() { Dock = DockStyle.Fill };
    readonly CheckBox _useVer = new() { Text = "Использовать версию:", AutoSize = true };
    readonly ComboBox _ver = new() { Width = 160 };

    public string Parameters => _line.Text.Trim();
    public LaunchMode Mode => _rbCfg.Checked ? LaunchMode.Designer : LaunchMode.Enterprise;
    public bool RunAsAdmin => _admin.Checked;
    public string? ExternalProcessing => _useEpf.Checked ? _epf.Text.Trim() : "";
    public string? Version => _useVer.Checked && _ver.Text.Trim().Length > 0 ? _ver.Text.Trim() : null;

    /// <param name="launchMode">true — "Запуск с параметрами" with launch options; false — just edit the string.</param>
    public LaunchParamsForm(AppSettings settings, string baseName, string initial, bool launchMode,
        IReadOnlyList<Platform>? platforms = null, BaseExtras? x = null, LaunchMode mode = LaunchMode.Enterprise)
    {
        _settings = settings;
        _launchMode = launchMode;
        Text = launchMode ? "Запуск с параметрами" : "Параметры запуска 1С:Предприятие 8";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(820, launchMode ? 620 : 540);
        MinimumSize = new Size(600, 420);
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false;
        MinimizeBox = false;

        var title = new Label
        {
            Text = baseName, Dock = DockStyle.Top, Height = 34, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold),
            ForeColor = Color.FromArgb(40, 90, 150), Padding = new Padding(10, 8, 0, 0), BackColor = SystemColors.Window,
        };

        // Parameter string
        var lineBox = new TableLayoutPanel { Dock = DockStyle.Top, Height = 58, ColumnCount = 2, Padding = new Padding(8, 4, 8, 0) };
        lineBox.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        lineBox.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var lbl = new Label { Text = "Строка параметров", AutoSize = true };
        lineBox.Controls.Add(lbl);
        lineBox.SetColumnSpan(lbl, 2);
        lineBox.Controls.Add(_line);
        var clear = new Button { Text = "✕", Width = 30, Height = 25, Margin = new Padding(3, 2, 0, 0) };
        new ToolTip().SetToolTip(clear, "Очистить строку");
        clear.Click += (_, _) => { _line.Clear(); _line.Focus(); };
        lineBox.Controls.Add(clear);
        _line.Text = initial;

        // Catalog
        _list.Columns.Add("Параметр", 260);
        _list.Columns.Add("Описание", 470);
        _list.Resize += (_, _) => { if (_list.Columns.Count > 1) _list.Columns[1].Width = Math.Max(150, _list.ClientSize.Width - _list.Columns[0].Width - 4); };
        _list.DoubleClick += (_, _) => InsertSelected();
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { InsertSelected(); e.Handled = e.SuppressKeyPress = true; } };
        _list.SelectedIndexChanged += (_, _) => ShowHint();

        var side = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 120, FlowDirection = FlowDirection.TopDown, Padding = new Padding(6, 0, 0, 0) };
        Button SideBtn(string text, Action a)
        {
            var b = new Button { Text = text, Width = 108, Height = 28 };
            b.Click += (_, _) => a();
            side.Controls.Add(b);
            return b;
        }
        SideBtn("Вставить", InsertSelected);
        side.Controls.Add(new Label { Height = 8 });
        SideBtn("Свой ключ…", AddCustom);
        var edit = SideBtn("Изменить…", EditCustom);
        var del = SideBtn("Удалить", DeleteCustom);
        _list.SelectedIndexChanged += (_, _) =>
        {
            bool custom = SelectedDef is { } d && _settings.CustomParams.Contains(d);
            edit.Enabled = del.Enabled = custom;
        };

        var middle = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 0) };
        middle.Controls.Add(_list);
        middle.Controls.Add(side);
        middle.Controls.Add(_hint);

        // Bottom
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, ColumnCount = 3, AutoSize = true, Padding = new Padding(8, 4, 8, 8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var ok = new Button { Text = launchMode ? "Продолжить →" : "OK", Width = 130, Height = 30, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Отмена", Width = 100, Height = 30, DialogResult = DialogResult.Cancel };
        var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        btns.Controls.Add(ok);
        btns.Controls.Add(cancel);

        if (launchMode)
        {
            var modes = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty };
            modes.Controls.AddRange(new Control[] { _rbEnt, _rbCfg });
            bottom.Controls.Add(new Label { Text = "Режим:", AutoSize = true, Margin = new Padding(3, 6, 3, 3) });
            bottom.Controls.Add(modes);
            bottom.SetColumnSpan(modes, 2);
            bottom.Controls.Add(_admin);
            bottom.SetColumnSpan(_admin, 3);
            bottom.Controls.Add(_useEpf);
            var epfRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 30, Margin = Padding.Empty };
            epfRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            epfRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var browse = new Button { Text = "...", Width = 32, Height = 25 };
            browse.Click += (_, _) =>
            {
                using var d = new OpenFileDialog { Filter = "Внешние обработки и отчёты|*.epf;*.erf|Все файлы|*.*" };
                if (d.ShowDialog(this) == DialogResult.OK) { _epf.Text = d.FileName; _useEpf.Checked = true; }
            };
            epfRow.Controls.Add(_epf);
            epfRow.Controls.Add(browse);
            bottom.Controls.Add(epfRow);
            bottom.SetColumnSpan(epfRow, 2);
            bottom.Controls.Add(_useVer);
            bottom.Controls.Add(_ver);
            bottom.SetColumnSpan(_ver, 2);
            bottom.Controls.Add(btns);
            bottom.SetColumnSpan(btns, 3);

            if (platforms != null)
            {
                foreach (var m in platforms.Select(p => $"{p.Version.Major}.{p.Version.Minor}").Distinct()) _ver.Items.Add(m);
                foreach (var p in platforms) _ver.Items.Add(p.Version.ToString());
            }
            if (x != null)
            {
                _admin.Checked = x.RunAsAdmin;
                _epf.Text = x.ExternalProcessing;
                _useEpf.Checked = x.ExternalProcessing.Length > 0;
            }
            _rbCfg.Checked = mode == LaunchMode.Designer;
            _rbEnt.CheckedChanged += (_, _) => FillList();
            _epf.TextChanged += (_, _) => _useEpf.Checked = _epf.Text.Trim().Length > 0;
            _ver.TextChanged += (_, _) => _useVer.Checked = _ver.Text.Trim().Length > 0;
        }
        else
        {
            bottom.Controls.Add(new Label
            {
                Text = "Двойной щелчок или Enter — вставить ключ в строку.", AutoSize = true, ForeColor = SystemColors.GrayText,
                Margin = new Padding(3, 8, 3, 3),
            });
            bottom.SetColumnSpan(bottom.Controls[^1], 2);
            bottom.Controls.Add(btns);
        }

        Controls.Add(middle);
        Controls.Add(lineBox);
        Controls.Add(title);
        Controls.Add(bottom);
        AcceptButton = ok;
        CancelButton = cancel;
        FillList();
        Shown += (_, _) => { _line.Focus(); _line.SelectionStart = _line.TextLength; };
    }

    LaunchParamDef? SelectedDef => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as LaunchParamDef : null;

    void FillList()
    {
        var keep = SelectedDef;
        _list.BeginUpdate();
        _list.Items.Clear();
        var wanted = !_launchMode ? "" : _rbCfg.Checked ? "D" : "E";
        void AddDef(LaunchParamDef d, bool custom)
        {
            if (wanted.Length > 0 && d.Mode.Length > 0 && d.Mode != wanted) return;
            var key = d.Value.Length > 0 ? $"{d.Key} <{d.Value}>" : d.Key;
            var it = new ListViewItem(new[] { key, d.Description }) { Tag = d };
            if (custom) it.ForeColor = Color.FromArgb(30, 100, 40);
            _list.Items.Add(it);
        }
        foreach (var d in _settings.CustomParams) AddDef(d, true);
        foreach (var d in LaunchParams.BuiltIn) AddDef(d, false);
        _list.EndUpdate();
        if (keep != null)
            foreach (ListViewItem it in _list.Items)
                if (it.Tag == keep) { it.Selected = true; it.EnsureVisible(); }
        if (_list.SelectedItems.Count == 0 && _list.Items.Count > 0) _list.Items[0].Selected = true;
    }

    void ShowHint()
    {
        if (SelectedDef is not { } d) { _hint.Text = ""; return; }
        var where = d.Mode switch { "E" => " (1С:Предприятие)", "D" => " (Конфигуратор)", _ => "" };
        _hint.Text = $"{d.Key}{(d.Value.Length > 0 ? " <" + d.Value + ">" : "")} — {d.Description}{where}";
    }

    void InsertSelected()
    {
        if (SelectedDef is not { } d) return;
        string? value = null;
        if (d.Value.Length > 0)
        {
            var r = Prompt.Show(this, d.Key, ($"Значение ({d.Value}):", ""));
            if (r == null) return;
            value = r[0].Trim();
        }
        _line.Text = LaunchParams.Append(_line.Text, d.Key, value);
        _line.SelectionStart = _line.TextLength;
    }

    void AddCustom()
    {
        var r = Prompt.Show(this, "Свой ключ запуска", ("Ключ (например /MyKey):", "/"), ("Описание:", ""), ("Подсказка к значению:", ""));
        if (r == null || r[0].Trim().Length < 2) return;
        var d = new LaunchParamDef { Key = r[0].Trim(), Description = r[1].Trim(), Value = r[2].Trim() };
        _settings.CustomParams.Add(d);
        FillList();
        Select(d);
    }

    void EditCustom()
    {
        if (SelectedDef is not { } d || !_settings.CustomParams.Contains(d)) return;
        var r = Prompt.Show(this, "Свой ключ запуска", ("Ключ:", d.Key), ("Описание:", d.Description), ("Подсказка к значению:", d.Value));
        if (r == null || r[0].Trim().Length < 2) return;
        d.Key = r[0].Trim(); d.Description = r[1].Trim(); d.Value = r[2].Trim();
        FillList();
    }

    void DeleteCustom()
    {
        if (SelectedDef is not { } d || !_settings.CustomParams.Contains(d)) return;
        _settings.CustomParams.Remove(d);
        FillList();
    }

    void Select(LaunchParamDef d)
    {
        foreach (ListViewItem it in _list.Items)
            if (it.Tag == d) { it.Selected = true; it.EnsureVisible(); }
    }
}
