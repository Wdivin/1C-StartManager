using StartManager.Core;

namespace StartManager.UI;

/// <summary>Editor of backup scenarios and the default backup folder.</summary>
public sealed class BackupScriptsForm : Form
{
    readonly AppSettings _settings;
    readonly List<BackupScript> _work;
    readonly ListBox _list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly TextBox _name = new() { Dock = DockStyle.Fill };
    readonly TextBox _descr = new() { Dock = DockStyle.Fill };
    readonly ComboBox _format = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly TextBox _template = new() { Dock = DockStyle.Fill };
    readonly TextBox[] _targets = { new() { Dock = DockStyle.Fill }, new() { Dock = DockStyle.Fill }, new() { Dock = DockStyle.Fill } };
    readonly CheckBox[] _useTargets = { new() { Text = "Каталог 1:", AutoSize = true, Checked = true }, new() { Text = "Каталог 2:", AutoSize = true }, new() { Text = "Каталог 3:", AutoSize = true } };
    readonly ComboBox _compression = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly NumericUpDown _split = new() { Maximum = 100000, Width = 100 };
    readonly NumericUpDown _keep = new() { Maximum = 1000, Width = 100 };
    readonly CheckBox _whole = new() { Text = "Архивировать весь каталог базы (не только 1Cv8.1CD)", AutoSize = true };
    readonly TextBox _defaultFolder = new() { Dock = DockStyle.Fill };
    BackupScript? _current;
    bool _loading;

    public BackupScriptsForm(AppSettings settings)
    {
        _settings = settings;
        _work = settings.BackupScripts.Select(Clone).ToList();
        Text = "Сценарии резервирования";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(900, 600);
        MinimumSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        _format.Items.AddRange(new object[] { "Выгрузка данных (*.dt)", "Выгрузка конфигурации (*.cf)", "Архив ZIP (файловая база)", "Архив 7z (нужен 7-Zip)", "Архив RAR (нужен WinRAR)" });
        _compression.Items.AddRange(new object[] { "Без сжатия", "Быстрое", "Обычное", "Максимальное" });

        var left = new Panel { Dock = DockStyle.Left, Width = 260, Padding = new Padding(8) };
        var lbtn = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        var add = new Button { Text = "Добавить", Width = 115 };
        var del = new Button { Text = "Удалить", Width = 115 };
        add.Click += (_, _) => { var s = new BackupScript { Name = "Новый сценарий", Format = BackupFormat.Dt }; _work.Add(s); RefreshList(s); };
        del.Click += (_, _) =>
        {
            if (_current == null) return;
            if (MessageBox.Show(this, $"Удалить сценарий «{_current.Name}»? Сами резервные копии не удаляются.", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _work.Remove(_current); _current = null; RefreshList(_work.FirstOrDefault());
        };
        lbtn.Controls.AddRange(new Control[] { add, del });
        left.Controls.Add(_list);
        left.Controls.Add(lbtn);

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8), AutoScroll = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(Control label, Control c) { t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); label.Margin = new Padding(3, 7, 3, 3); t.Controls.Add(label); t.Controls.Add(c); }
        Label L(string s) => new() { Text = s, AutoSize = true };
        Row(L("Наименование:"), _name);
        Row(L("Описание:"), _descr);
        Row(L("Формат:"), _format);
        Row(L("Шаблон имени:"), _template);
        var hint = L("{Prefix} — префикс базы, {IBName} — имя базы, {Date4} — дата и время, {Date}, {Time}, {Script}");
        hint.ForeColor = SystemColors.GrayText;
        Row(L(""), hint);
        for (int i = 0; i < 3; i++) Row(_useTargets[i], WithBrowse(_targets[i]));
        var hint2 = L("Пустой каталог = каталог резервных копий, указанный в параметрах базы.");
        hint2.ForeColor = SystemColors.GrayText;
        Row(L(""), hint2);
        Row(L("Сжатие:"), _compression);
        Row(L("Тома по, МБ:"), _split);
        Row(L("Хранить копий:"), _keep);
        var hint3 = L("0 — хранить все. Иначе старые копии этой базы удаляются после успешной выгрузки.");
        hint3.ForeColor = SystemColors.GrayText;
        Row(L(""), hint3);
        Row(L(""), _whole);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var sep = new Label { Text = "", Height = 12 };
        t.Controls.Add(sep); t.SetColumnSpan(sep, 2);
        Row(L("Каталог по умолчанию:"), WithBrowse(_defaultFolder));

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(8) };
        var ok = new Button { Text = "OK", Width = 100 };
        var cancel = new Button { Text = "Отмена", Width = 100, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => { Store(); _settings.BackupScripts = _work; _settings.DefaultBackupFolder = _defaultFolder.Text.Trim(); DialogResult = DialogResult.OK; };
        bottom.Controls.AddRange(new Control[] { cancel, ok });
        AcceptButton = ok; CancelButton = cancel;

        Controls.Add(t);
        Controls.Add(left);
        Controls.Add(bottom);

        _defaultFolder.Text = settings.DefaultBackupFolder;
        _list.SelectedIndexChanged += (_, _) => { if (_loading) return; Store(); Show(_list.SelectedItem as BackupScript); };
        _name.TextChanged += (_, _) =>
        {
            if (_loading || _current == null || _list.SelectedIndex < 0) return;
            _current.Name = _name.Text;
            _loading = true;
            _list.Items[_list.SelectedIndex] = _current; // refresh the caption in the list
            _loading = false;
        };
        _format.SelectedIndexChanged += (_, _) => UpdateEnabled();
        RefreshList(_work.FirstOrDefault());
    }

    Control WithBrowse(TextBox box)
    {
        var p = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 30, Margin = Padding.Empty };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        p.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var b = new Button { Text = "...", AutoSize = true };
        b.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = box.Text };
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
        };
        p.Controls.Add(box); p.Controls.Add(b);
        return p;
    }

    void RefreshList(BackupScript? select)
    {
        _list.Items.Clear();
        foreach (var s in _work) _list.Items.Add(s);
        if (select != null) _list.SelectedItem = select; else Show(null);
    }

    void Show(BackupScript? s)
    {
        _loading = true;
        _current = s;
        foreach (var c in new Control[] { _name, _descr, _format, _template, _compression, _split, _keep, _whole })
            c.Enabled = s != null;
        for (int i = 0; i < 3; i++) { _useTargets[i].Enabled = s != null; _targets[i].Parent!.Enabled = s != null; }
        if (s != null)
        {
            _name.Text = s.Name;
            _descr.Text = s.Description;
            _format.SelectedIndex = (int)s.Format;
            _template.Text = s.FileNameTemplate;
            for (int i = 0; i < 3; i++)
            {
                _useTargets[i].Checked = i < s.Targets.Count;
                _targets[i].Text = i < s.Targets.Count ? s.Targets[i] : "";
            }
            _compression.SelectedIndex = Math.Clamp(s.Compression, 0, 3);
            _split.Value = Math.Clamp(s.SplitVolumeMb, 0, (int)_split.Maximum);
            _keep.Value = Math.Clamp(s.KeepLast, 0, (int)_keep.Maximum);
            _whole.Checked = s.WholeFolder;
        }
        _loading = false;
        UpdateEnabled();
    }

    void UpdateEnabled()
    {
        var f = (BackupFormat)Math.Max(0, _format.SelectedIndex);
        bool archive = f is BackupFormat.Zip or BackupFormat.SevenZip or BackupFormat.Rar;
        _compression.Enabled = archive;
        _whole.Enabled = archive;
        _split.Enabled = f is BackupFormat.SevenZip or BackupFormat.Rar;
    }

    void Store()
    {
        if (_current == null || _loading) return;
        _current.Name = _name.Text.Trim().Length == 0 ? "Без имени" : _name.Text.Trim();
        _current.Description = _descr.Text.Trim();
        _current.Format = (BackupFormat)Math.Max(0, _format.SelectedIndex);
        _current.FileNameTemplate = _template.Text.Trim().Length == 0 ? "{Prefix}_{IBName}_{Date4}" : _template.Text.Trim();
        _current.Targets = Enumerable.Range(0, 3).Where(i => _useTargets[i].Checked).Select(i => _targets[i].Text.Trim()).ToList();
        if (_current.Targets.Count == 0) _current.Targets.Add("");
        _current.Compression = Math.Max(0, _compression.SelectedIndex);
        _current.SplitVolumeMb = (int)_split.Value;
        _current.KeepLast = (int)_keep.Value;
        _current.WholeFolder = _whole.Checked;
    }

    static BackupScript Clone(BackupScript s) => new()
    {
        Id = s.Id, Name = s.Name, Description = s.Description, Format = s.Format, FileNameTemplate = s.FileNameTemplate,
        Targets = s.Targets.ToList(), Compression = s.Compression, SplitVolumeMb = s.SplitVolumeMb, KeepLast = s.KeepLast, WholeFolder = s.WholeFolder,
    };
}
