using StartManager.Core;

namespace StartManager.UI;

/// <summary>Search for file infobases (1Cv8.1CD) that are not in the list, and register selected ones.</summary>
public sealed class ScanForm : Form
{
    readonly InfoBaseStore _store;
    readonly AppSettings _settings;
    readonly ListBox _roots = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    readonly ListView _found = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, LabelEdit = true };
    readonly ComboBox _folder = new() { Width = 260 };
    readonly Label _progress = new() { Dock = DockStyle.Bottom, Height = 22, AutoEllipsis = true, ForeColor = SystemColors.GrayText };
    readonly Button _search = new() { Text = "Искать", Width = 110 };
    readonly Button _add = new() { Text = "Добавить отмеченные", Width = 180, Enabled = false };
    CancellationTokenSource? _cts;

    public int Added { get; private set; }

    public ScanForm(InfoBaseStore store, AppSettings settings)
    {
        _store = store; _settings = settings;
        Text = "Поиск незарегистрированных баз";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(900, 620);
        MinimumSize = new Size(700, 480);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        // Where to search
        var top = new GroupBox { Text = "Где искать (поиск по подкаталогам)", Dock = DockStyle.Top, Height = 160, Padding = new Padding(8) };
        var rb = new FlowLayoutPanel { Dock = DockStyle.Right, FlowDirection = FlowDirection.TopDown, Width = 140 };
        var addRoot = new Button { Text = "Добавить…", Width = 125 };
        var delRoot = new Button { Text = "Убрать", Width = 125 };
        var drives = new Button { Text = "Все диски", Width = 125 };
        addRoot.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog();
            if (d.ShowDialog(this) == DialogResult.OK && !_roots.Items.Contains(d.SelectedPath)) _roots.Items.Add(d.SelectedPath);
        };
        delRoot.Click += (_, _) => { if (_roots.SelectedItem != null) _roots.Items.Remove(_roots.SelectedItem); };
        drives.Click += (_, _) =>
        {
            foreach (var dr in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                if (!_roots.Items.Contains(dr.RootDirectory.FullName)) _roots.Items.Add(dr.RootDirectory.FullName);
        };
        rb.Controls.AddRange(new Control[] { addRoot, delRoot, drives });
        top.Controls.Add(_roots);
        top.Controls.Add(rb);

        _found.Columns.Add("Имя в списке (F2 — изменить)", 260);
        _found.Columns.Add("Каталог", 400);
        _found.Columns.Add("Размер", 90, HorizontalAlignment.Right);
        _found.Columns.Add("Изменена", 120);
        _found.ItemChecked += (_, _) => _add.Enabled = _found.CheckedItems.Count > 0 && _cts == null;
        _found.KeyDown += (_, e) => { if (e.KeyCode == Keys.F2 && _found.SelectedItems.Count > 0) _found.SelectedItems[0].BeginEdit(); };

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(6), FlowDirection = FlowDirection.LeftToRight };
        bottom.Controls.Add(_search);
        bottom.Controls.Add(new Label { Text = "В папку списка:", AutoSize = true, Margin = new Padding(16, 9, 3, 3) });
        bottom.Controls.Add(_folder);
        bottom.Controls.Add(_add);
        var all = new Button { Text = "Отметить все", Width = 120 };
        all.Click += (_, _) => { foreach (ListViewItem i in _found.Items) i.Checked = true; };
        bottom.Controls.Add(all);

        var mid = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 0) };
        mid.Controls.Add(_found);
        mid.Controls.Add(_progress);

        Controls.Add(mid);
        Controls.Add(top);
        Controls.Add(bottom);

        foreach (var r in settings.ScanFolders) _roots.Items.Add(r);
        if (_roots.Items.Count == 0)
        {
            // Sensible default: folders of already registered file bases (their parents)
            foreach (var p in store.Bases.Where(b => b.IsFile).Select(b => Path.GetDirectoryName(BaseScanner.Normalize(b.ConnectParam("File") ?? "")))
                         .Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.GetDirectoryName(p!) ?? p).Distinct(StringComparer.OrdinalIgnoreCase))
                if (p != null && Directory.Exists(p)) _roots.Items.Add(p);
        }
        _folder.Items.AddRange(store.AllFolders().Cast<object>().ToArray());
        if (!_folder.Items.Contains("/")) _folder.Items.Insert(0, "/");
        _folder.Text = "/";

        _search.Click += async (_, _) => await DoSearch();
        _add.Click += (_, _) => AddChecked();
        FormClosing += (_, _) =>
        {
            _cts?.Cancel();
            _settings.ScanFolders = _roots.Items.Cast<string>().ToList();
        };
    }

    async Task DoSearch()
    {
        if (_cts != null) { _cts.Cancel(); return; }
        var roots = _roots.Items.Cast<string>().ToList();
        if (roots.Count == 0) { MessageBox.Show(this, "Добавьте каталоги для поиска.", Text); return; }
        _cts = new CancellationTokenSource();
        _search.Text = "Остановить";
        _add.Enabled = false;
        _found.Items.Clear();
        var bases = _store.Bases.ToList();
        var last = DateTime.MinValue;
        void Progress(string dir)
        {
            if ((DateTime.Now - last).TotalMilliseconds < 150) return;
            last = DateTime.Now;
            BeginInvoke(() => _progress.Text = dir);
        }
        try
        {
            var found = await Task.Run(() => BaseScanner.Scan(roots, bases, Progress, _cts.Token));
            foreach (var f in found)
                _found.Items.Add(new ListViewItem(new[] { f.SuggestedName, f.Folder, Backup.FormatSize(f.Size), f.Modified.ToString("dd.MM.yyyy") }) { Tag = f, Checked = false });
            _progress.Text = found.Count == 0 ? "Незарегистрированных баз не найдено." : $"Найдено незарегистрированных баз: {found.Count}";
        }
        catch (OperationCanceledException) { _progress.Text = "Поиск остановлен."; }
        finally
        {
            _cts.Dispose(); _cts = null;
            _search.Text = "Искать";
            _add.Enabled = _found.CheckedItems.Count > 0;
        }
    }

    void AddChecked()
    {
        var folder = InfoBaseStore.NormalizeFolder(_folder.Text);
        var items = _found.CheckedItems.Cast<ListViewItem>().ToList();
        foreach (var it in items)
        {
            var f = (FoundBase)it.Tag!;
            var name = UniqueName(it.Text.Trim().Length == 0 ? f.SuggestedName : it.Text.Trim());
            _store.Add(name, ConnectionString.File(f.Folder), folder);
            _found.Items.Remove(it);
            Added++;
        }
        _progress.Text = $"Добавлено в список: {items.Count}";
        _add.Enabled = false;
    }

    string UniqueName(string name)
    {
        var n = name;
        for (int i = 2; _store.Bases.Any(b => b.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)); i++) n = $"{name} ({i})";
        return n;
    }
}
