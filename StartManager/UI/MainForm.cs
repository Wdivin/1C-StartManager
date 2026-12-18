using System.Diagnostics;
using StartManager.Core;

namespace StartManager.UI;

public sealed class MainForm : Form
{
    readonly AppSettings _settings;
    readonly InfoBaseStore _store;
    readonly bool _offscreen;
    List<Platform> _platforms = new();

    readonly BaseTree _tree = new() { Dock = DockStyle.Fill };
    readonly TextBox _search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Поиск по имени или пути  (Ctrl+F)" };
    readonly DetailsView _details = new() { Dock = DockStyle.Fill };
    readonly Dictionary<string, long> _sizes = new(StringComparer.OrdinalIgnoreCase); // 1Cv8.1CD size by base dir, -1 = unknown
    readonly HashSet<string> _sizing = new(StringComparer.OrdinalIgnoreCase);
    readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly NotifyIcon _tray = new() { Text = "1C StartManager" };
    bool _reallyExit;
    UpdateInfo? _update;
    bool _updating;
    readonly ToolStripButton _updateBtn = new()
    {
        Visible = false, Alignment = ToolStripItemAlignment.Right, DisplayStyle = ToolStripItemDisplayStyle.Text,
        ForeColor = Color.FromArgb(20, 120, 40), Font = new Font("Segoe UI", 10f, FontStyle.Bold),
    };

    /// <param name="v8iPath">Other list file (off-screen rendering with demo data).</param>
    /// <param name="offscreen">Never shown: no tray icon, no list autosave.</param>
    public MainForm(AppSettings settings, string? v8iPath = null, bool offscreen = false)
    {
        _settings = settings;
        Launcher.AllowOrdinary = settings.UseOrdinaryApp;
        _store = new InfoBaseStore(v8iPath);
        _offscreen = offscreen;
        Text = $"1C StartManager {Updater.CurrentText}";
        Font = new Font("Segoe UI", 9.75f);
        BackColor = Color.White;
        ToolStripManager.Renderer = new Theme.FlatRenderer();
        Size = new Size(980, 680);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        if (_settings.WindowBounds is { Length: 4 } wb && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(wb[0], wb[1], wb[2], wb[3]))))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(wb[0], wb[1], wb[2], wb[3]);
        }

        var tools = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(8, 5, 8, 5), BackColor = Color.White,
        };
        _search.PlaceholderText = "Поиск (Ctrl+F)";
        var searchHost = _searchHost = new ToolStripControlHost(new SearchBox(_search)) { AutoSize = false, Margin = new Padding(0, 1, 6, 1), Visible = false };
        tools.Items.Add(searchHost);
        _searchBtn = Btn("Поиск", "Ctrl+F", Theme.GSearch, Color.FromArgb(70, 80, 98), () => ShowSearch(null));
        _searchBtn.DisplayStyle = ToolStripItemDisplayStyle.Image;
        tools.Items.Add(_searchBtn);
        // Click = launch as usual; the arrow opens the other ways to launch 1С:Предприятие.
        var launchBtn = new ToolStripSplitButton("1С:Предприятие")
        {
            Tag = (Theme.GPlay, Theme.Green), DisplayStyle = ToolStripItemDisplayStyle.ImageAndText, Font = new Font(Font, FontStyle.Bold),
            ToolTipText = "1С:Предприятие (Enter). Стрелка — другие варианты запуска", Padding = new Padding(3, 2, 3, 2),
        };
        launchBtn.ButtonClick += (_, _) => Launch(LaunchMode.Enterprise);
        FillLaunchMenu(launchBtn.DropDown);
        tools.Items.Add(launchBtn);
        tools.Items.Add(Btn("Конфигуратор", "Ctrl+Enter", Theme.GWrench, Theme.Accent, () => Launch(LaunchMode.Designer)));
        tools.Items.Add(new ToolStripSeparator());
        var addBtn = Btn("Добавить базу", "Ins", Theme.GAdd, Color.FromArgb(70, 80, 98), AddBase);
        addBtn.DisplayStyle = ToolStripItemDisplayStyle.Image;
        tools.Items.Add(addBtn);
        var more = new ToolStripDropDownButton
        {
            DisplayStyle = ToolStripItemDisplayStyle.Image, ShowDropDownArrow = false, ToolTipText = "Изменить, удалить…",
            Tag = (Theme.GMore, Color.FromArgb(70, 80, 98)), Padding = new Padding(3, 2, 3, 2),
        };
        more.DropDownItems.Add(new ToolStripMenuItem("Свойства базы…", null, (_, _) => EditBase()) { ShortcutKeyDisplayString = "F2" });
        more.DropDownItems.Add(new ToolStripMenuItem("Сведения о базе…", null, (_, _) => ShowBaseInfo()) { ShortcutKeyDisplayString = "Ctrl+I" });
        more.DropDownItems.Add(new ToolStripMenuItem("Запуск с параметрами…", null, (_, _) => LaunchWithParams()) { ShortcutKeyDisplayString = "Ctrl+Shift+Enter" });
        more.DropDownItems.Add(new ToolStripSeparator());
        var moreDel = new ToolStripMenuItem("Удалить из списка", null, (_, _) => DeleteBase()) { ShortcutKeyDisplayString = "Del" };
        more.DropDownItems.Add(moreDel);
        more.DropDownOpening += (_, _) => moreDel.Enabled = Selected is { } sb && !sb.ReadOnly && !Extras(sb).NoDelete;
        tools.Items.Add(more);
        tools.Items.Add(new ToolStripSeparator());
        var refreshBtn = Btn("Обновить список", "F5", Theme.GRefresh, Color.FromArgb(70, 80, 98), Reload);
        refreshBtn.DisplayStyle = ToolStripItemDisplayStyle.Image;
        tools.Items.Add(refreshBtn);
        tools.Items.Add(new ToolStripSeparator());
        var bk = new ToolStripDropDownButton("Резервирование") { Tag = (Theme.GSave, Color.FromArgb(70, 80, 98)), DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Резервное копирование баз" };
        bk.DropDownItems.Add(new ToolStripMenuItem("Выгрузить…", null, (_, _) => OpenBackup(false)) { ShortcutKeyDisplayString = "Ctrl+Shift+F5" });
        bk.DropDownItems.Add(new ToolStripMenuItem("Список копий / восстановление…", null, (_, _) => OpenBackup(true)) { ShortcutKeyDisplayString = "Ctrl+Shift+F7" });
        bk.DropDownItems.Add(new ToolStripSeparator());
        bk.DropDownItems.Add("Сценарии резервирования…", null, (_, _) => EditScripts());
        tools.Items.Add(bk);
        var cache = new ToolStripDropDownButton("Кеш") { Tag = (Theme.GBroom, Color.FromArgb(70, 80, 98)), DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Очистка кеша" };
        cache.DropDownItems.Add("Очистить программный кеш базы", null, (_, _) => QuickCache(true, false));
        cache.DropDownItems.Add("Очистить пользовательский кеш базы", null, (_, _) => QuickCache(false, true));
        cache.DropDownItems.Add("Очистить весь кеш базы", null, (_, _) => QuickCache(true, true));
        cache.DropDownItems.Add(new ToolStripSeparator());
        cache.DropDownItems.Add("Очистка кеша всех баз…", null, (_, _) => OpenCache());
        tools.Items.Add(cache);
        var menu = new ToolStripDropDownButton("Сервис") { Alignment = ToolStripItemAlignment.Right, Tag = (Theme.GMenu, Color.FromArgb(70, 80, 98)), DisplayStyle = ToolStripItemDisplayStyle.Image, ToolTipText = "Сервис и настройки" };
        menu.DropDownItems.Add("Найти базы на диске…", null, (_, _) => OpenScan());
        var lists = new ToolStripMenuItem("Список баз");
        lists.DropDownItems.Add("Копии списка / восстановление…", null, (_, _) => OpenListBackups());
        lists.DropDownItems.Add("Сохранить копию списка сейчас", null, (_, _) => SaveListCopy());
        var autoItem = new ToolStripMenuItem("Автосохранение списка") { CheckOnClick = true };
        autoItem.CheckedChanged += (_, _) => { _settings.ListAutoSave = autoItem.Checked; SaveSettings(); };
        lists.DropDownOpening += (_, _) => autoItem.Checked = _settings.ListAutoSave;
        lists.DropDownItems.Add(autoItem);
        menu.DropDownItems.Add(lists);
        menu.DropDownItems.Add("Очистка кеша…", null, (_, _) => OpenCache());
        menu.DropDownItems.Add("Проверить обновления…", null, async (_, _) => await CheckUpdates(manual: true));
        menu.DropDownItems.Add("Открыть ibases.v8i в блокноте", null, (_, _) => Process.Start("notepad.exe", Q(_store.UserFile)));
        menu.DropDownItems.Add(new ToolStripSeparator());
        menu.DropDownItems.Add(new ToolStripMenuItem("Настройки…", null, (_, _) => ShowSettings()) { ShortcutKeyDisplayString = "Ctrl+," });
        menu.DropDownItems.Add(new ToolStripSeparator());
        menu.DropDownItems.Add("Выход", null, (_, _) => { _reallyExit = true; Close(); });
        tools.Items.Add(menu);

        var header = new BaseTreeHeader(_tree);
        var split = _split = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 4, BackColor = Color.White,
            FixedPanel = FixedPanel.Panel2,
        };
        split.Panel1.Controls.Add(_tree);
        split.Panel1.Controls.Add(header);
        split.Panel2.Controls.Add(_details);

        var statusStrip = new StatusStrip { SizingGrip = false, Padding = new Padding(10, 0, 10, 0) };
        _status.ForeColor = Theme.Dim;
        statusStrip.Items.Add(_status);

        Controls.Add(split);
        Controls.Add(tools);
        Controls.Add(statusStrip);

        void ApplyLayout()
        {
            searchHost.Size = new Size(LogicalToDeviceUnits(160), LogicalToDeviceUnits(28));
            var px = LogicalToDeviceUnits(18);
            tools.ImageScalingSize = new Size(px, px);
            foreach (ToolStripItem it in tools.Items)
                if (it.Tag is ValueTuple<string, Color> t) it.Image = Theme.Glyph(t.Item1, t.Item2, px);
        }
        ApplyLayout();
        DpiChanged += (_, _) => BeginInvoke(ApplyLayout);
        Load += (_, _) =>
        {
            ApplyLayout();
            FixSplit();
        };

        _tree.ContextMenuStrip = BuildContextMenu();
        _tree.AfterSelect += (_, _) => ShowDetails();
        _tree.AfterExpand += (_, e) => { if (!_building && e.Node != null) _expanded.Add(e.Node.Name); };
        _tree.AfterCollapse += (_, e) => { if (!_building && e.Node != null) _expanded.Remove(e.Node.Name); };
        _tree.NodeMouseDoubleClick += (_, e) => { if (e.Node?.Tag is InfoBase b) Launch(Extras(b).DoubleClick); };
        _tree.NodeMouseClick += (_, e) => { if (e.Button == MouseButtons.Right) _tree.SelectedNode = e.Node; };
        _tree.KeyDown += TreeKeyDown;
        _search.TextChanged += (_, _) => RebuildTree();
        _search.LostFocus += (_, _) => { if (_search.TextLength == 0) BeginInvoke(HideSearchIfEmpty); };
        _tree.KeyPress += (_, e) =>
        {   // type-to-search: any letter or digit typed in the list opens the search field with it
            if (char.IsLetterOrDigit(e.KeyChar) && ModifierKeys is Keys.None or Keys.Shift) { ShowSearch(e.KeyChar.ToString()); e.Handled = true; }
        };
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down) { _tree.Focus(); e.Handled = true; }
            if (e.KeyCode == Keys.Enter) { _tree.Focus(); SelectFirstBase(); Launch(LaunchMode.Enterprise); e.Handled = e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.Escape) { _search.Clear(); _tree.Focus(); e.Handled = e.SuppressKeyPress = true; }
        };
        KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.F) { ShowSearch(null); e.Handled = true; }
            if (e.Control && e.KeyCode == Keys.I && !_search.Focused) { ShowBaseInfo(); e.Handled = e.SuppressKeyPress = true; }
            if (e.Control && e.Shift && e.KeyCode == Keys.F5) { OpenBackup(false); e.Handled = true; return; }
            if (e.Control && e.Shift && e.KeyCode == Keys.F7) { OpenBackup(true); e.Handled = true; return; }
            if (e.KeyCode == Keys.F5) { Reload(); e.Handled = true; }
            if (e.KeyCode == Keys.Escape && !_search.Focused && _settings.TrayOnEsc) { HideToTray(); e.Handled = true; }
        };

        Resize += (_, _) => { if (WindowState == FormWindowState.Minimized && _settings.TrayOnMinimize && !_offscreen) HideToTray(); };
        _tray.DoubleClick += (_, _) => RestoreFromTray();
        _tray.ContextMenuStrip = BuildTrayMenu();
        _tray.Icon = Icon;
        _tray.Visible = !_offscreen;
        _tree.Describe = DescribeNode;

        FormClosing += OnClosing;
        Shown += async (_, _) =>
        {
            MeasureSizes();
            if (_offscreen) return; // demo window: no import prompt, no update check
            FirstRunImport();
            if (_settings.CheckUpdates && (_settings.LastUpdateCheck is not { } last || DateTime.Now - last > TimeSpan.FromHours(6)))
                await CheckUpdates(manual: false);
        };
        tools.Items.Add(_updateBtn);
        _updateBtn.Click += async (_, _) => { if (_update != null) await InstallUpdate(_update); };
        Reload();
    }

    SplitContainer _split = null!;
    void FixSplit() => _split.SplitterDistance = Math.Max(LogicalToDeviceUnits(200), _split.Height - LogicalToDeviceUnits(170));

    /// <summary>Off-screen / capture mode: show without taking focus from other windows.</summary>
    internal bool NoActivate;

    /// <summary>Started with --tray (Windows autostart): stay hidden in the tray until opened.</summary>
    internal bool StartInTray;

    protected override void SetVisibleCore(bool value)
    {
        if (StartInTray && value)
        {
            StartInTray = false;
            if (!IsHandleCreated) CreateHandle();
            ShowInTaskbar = false;
            value = false;
        }
        base.SetVisibleCore(value);
    }
    protected override bool ShowWithoutActivation => NoActivate;

    ToolStripControlHost _searchHost = null!;
    ToolStripButton _searchBtn = null!;

    /// <summary>Search is a magnifier icon; it opens into a field on click, Ctrl+F or typing in the list.</summary>
    internal void ShowSearch(string? initial)
    {
        _searchBtn.Visible = false;
        _searchHost.Visible = true;
        _search.Focus();
        if (initial != null) { _search.Text += initial; _search.SelectionStart = _search.TextLength; }
        else _search.SelectAll();
    }

    void HideSearchIfEmpty()
    {
        if (_search.TextLength > 0 || _search.Focused) return;
        _searchHost.Visible = false;
        _searchBtn.Visible = true;
    }

    static string Q(string s) => "\"" + s + "\"";

    ToolStripButton Btn(string text, string hint, string glyph, Color color, Action onClick)
    {
        var b = new ToolStripButton(text)
        {
            ToolTipText = $"{text} ({hint})", DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
            Tag = (glyph, color), Padding = new Padding(3, 2, 3, 2),
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    ContextMenuStrip BuildContextMenu()
    {
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem("1С:Предприятие", null, (_, _) => Launch(LaunchMode.Enterprise)) { ShortcutKeyDisplayString = "Enter" });
        m.Items.Add(new ToolStripMenuItem("Конфигуратор", null, (_, _) => Launch(LaunchMode.Designer)) { ShortcutKeyDisplayString = "Ctrl+Enter" });
        m.Items.Add(new ToolStripMenuItem("Запуск с параметрами…", null, (_, _) => LaunchWithParams()) { ShortcutKeyDisplayString = "Ctrl+Shift+Enter" });
        var runAs = new ToolStripMenuItem("Запустить как");
        FillLaunchMenu(runAs.DropDown);
        m.Items.Add(runAs);
        m.Items.Add(new ToolStripSeparator());
        var fav = new ToolStripMenuItem("Добавить в избранное", null, (_, _) => ToggleFavorite()) { ShortcutKeyDisplayString = "F8" };
        m.Items.Add(fav);
        m.Items.Add(new ToolStripMenuItem("Свойства информационной базы…", null, (_, _) => EditBase()) { ShortcutKeyDisplayString = "Alt+Enter" });
        m.Items.Add(new ToolStripMenuItem("Сведения о базе…", null, (_, _) => ShowBaseInfo()) { ShortcutKeyDisplayString = "Ctrl+I" });
        m.Items.Add("Копировать строку подключения", null, (_, _) => { if (Selected is { } b) Clipboard.SetText(b.Connect); });
        m.Items.Add("Копировать командную строку запуска", null, (_, _) => CopyCommandLine());
        m.Items.Add("Резервная копия…", null, (_, _) => OpenBackup(false));
        var cacheMenu = new ToolStripMenuItem("Очистить кеш");
        cacheMenu.DropDownItems.Add("Программный", null, (_, _) => QuickCache(true, false));
        cacheMenu.DropDownItems.Add("Пользовательский", null, (_, _) => QuickCache(false, true));
        cacheMenu.DropDownItems.Add("Весь", null, (_, _) => QuickCache(true, true));
        m.Items.Add(cacheMenu);
        m.Items.Add("Открыть каталог базы", null, (_, _) =>
        {
            if (Selected is { IsFile: true } b && Directory.Exists(b.ConnectParam("File"))) Process.Start("explorer.exe", Q(b.ConnectParam("File")!));
        });
        m.Items.Add(new ToolStripSeparator());
        var del = new ToolStripMenuItem("Удалить из списка", null, (_, _) => DeleteBase()) { ShortcutKeyDisplayString = "Del" };
        m.Items.Add(del);
        m.Opening += (_, e) =>
        {
            if (Selected is not { } b) { e.Cancel = true; return; }
            var x = Extras(b);
            fav.Text = x.Favorite ? "Удалить из избранного" : "Добавить в избранное";
            del.Enabled = !x.NoDelete && !b.ReadOnly;
        };
        return m;
    }

    ContextMenuStrip BuildTrayMenu()
    {
        var m = new ContextMenuStrip();
        m.Opening += (_, _) =>
        {
            m.Items.Clear();
            m.Items.Add("Открыть StartManager", null, (_, _) => RestoreFromTray());
            int px = m.LogicalToDeviceUnits(16);
            void Section(string title, IEnumerable<InfoBase> bases, Func<InfoBase, RowIcon> icon)
            {
                var list = bases.ToList();
                if (list.Count == 0) return;
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(new ToolStripLabel(title.ToUpperInvariant())
                {
                    ForeColor = Theme.Accent, Font = new Font(m.Font.FontFamily, m.Font.Size * 0.85f, FontStyle.Bold), Padding = new Padding(0, 2, 0, 0),
                });
                foreach (var b in list)
                {
                    // Click = 1С:Предприятие; the submenu has both modes.
                    var item = new ToolStripMenuItem(b.Name, Theme.IconBitmap(icon(b), px)) { ToolTipText = "Щелчок — 1С:Предприятие" };
                    item.Click += (_, _) => { m.Close(); Launch(b, LaunchMode.Enterprise); };
                    item.DropDownItems.Add("1С:Предприятие", null, (_, _) => Launch(b, LaunchMode.Enterprise));
                    item.DropDownItems.Add("Конфигуратор", null, (_, _) => Launch(b, LaunchMode.Designer));
                    m.Items.Add(item);
                }
            }
            var favs = _store.Bases.Where(b => Extras(b).Favorite).OrderBy(b => b.Name, StringComparer.InvariantCultureIgnoreCase).ToList();
            Section("Избранное", favs, _ => RowIcon.Star);
            Section("Последние", RecentBases().Where(b => !favs.Contains(b)), IconOf);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Выход", null, (_, _) => { _reallyExit = true; Close(); });
        };
        m.Items.Add("…");
        return m;
    }

    BaseExtras Extras(InfoBase b) => _settings.For(b.Id);

    InfoBase? Selected => _tree.SelectedNode?.Tag as InfoBase;

    IEnumerable<InfoBase> RecentBases() => _store.Bases
        .Where(b => b.Id.Length > 0 && _settings.Bases.TryGetValue(b.Id, out var x) && x.LastLaunch != null)
        .OrderByDescending(b => _settings.Bases[b.Id].LastLaunch)
        .Take(_settings.RecentCount);

    void Reload()
    {
        var selectedId = Selected?.Id;
        _sizes.Clear();
        try
        {
            _store.Load();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Не удалось прочитать {_store.UserFile}:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        if (!_offscreen) AutoSaveList(); // also catches changes made by 1C itself or by hand
        _platforms = PlatformRegistry.Discover(_settings);
        RebuildTree(selectedId);
        UpdateStatus();
    }

    void UpdateStatus()
    {
        var newest = _platforms.FirstOrDefault();
        _status.Text = $"Баз: {_store.Bases.Count}   Платформ: {_platforms.Count}" +
                       (newest != null ? $" (новейшая {newest})" : " — платформа 1С не найдена!") +
                       (_store.Warnings.Count > 0 ? "   ⚠ " + string.Join("; ", _store.Warnings) : "");
    }

    sealed record SectionTag(string Key, string Title, RowIcon Icon, int Count);

    readonly HashSet<InfoBase> _missing = new();
    readonly Dictionary<string, int> _folderCounts = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase) { "§fav", "§recent", "§all", "§found" };
    bool _building;

    /// <summary>Stable identity of a row across rebuilds (same base can be in Favorites and in its folder).</summary>
    static string? NodeKey(TreeNode? n) => n?.Tag switch
    {
        InfoBase b => n.Name + "|" + b.Id,
        string folder => "F|" + folder,
        SectionTag s => "S|" + s.Key,
        _ => null,
    };

    string _lastFilter = "";

    /// <param name="selectId">Base to select (any of its rows).</param>
    /// <param name="selectKey">Exact row to select (see <see cref="NodeKey"/>), wins over selectId.</param>
    void RebuildTree(string? selectId = null, string? selectKey = null)
    {
        var prevSelKey = NodeKey(_tree.SelectedNode);
        selectId ??= Selected?.Id;
        var topKey = NodeKey(_tree.TopNode);
        var filter = _search.Text.Trim();
        bool keepScroll = filter == _lastFilter;
        _lastFilter = filter;
        bool filtering = filter.Length > 0;
        bool Match(InfoBase b) => !filtering
            || b.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
            || b.Location.Contains(filter, StringComparison.OrdinalIgnoreCase);

        _building = true;
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        _missing.Clear();
        foreach (var b in _store.Bases) if (BaseScanner.IsMissing(b)) _missing.Add(b);

        TreeNode Section(string key, string title, RowIcon icon, int count)
        {
            var n = new TreeNode(title) { Tag = new SectionTag(key, title, icon, count), Name = key };
            _tree.Nodes.Add(n);
            return n;
        }

        if (!filtering)
        {
            var favs = _store.Bases.Where(b => Extras(b).Favorite).OrderBy(b => b.Name, StringComparer.InvariantCultureIgnoreCase).ToList();
            if (favs.Count > 0)
            {
                var s = Section("§fav", "Избранное", RowIcon.Star, favs.Count);
                foreach (var b in favs) s.Nodes.Add(BaseNode(b, "fav"));
            }
            if (_settings.ShowRecent)
            {
                var rec = RecentBases().ToList();
                if (rec.Count > 0)
                {
                    var s = Section("§recent", "Недавние", RowIcon.Clock, rec.Count);
                    foreach (var b in rec) s.Nodes.Add(BaseNode(b, "recent"));
                }
            }
        }

        var shown = _store.Bases.Where(Match).ToList();
        var all = Section(filtering ? "§found" : "§all", filtering ? "Найдено" : "Информационные базы", RowIcon.None, shown.Count);

        _folderCounts.Clear();
        foreach (var b in shown)
        {
            var f = InfoBaseStore.NormalizeFolder(b.Folder);
            while (f.Length > 1)
            {
                _folderCounts[f] = _folderCounts.GetValueOrDefault(f) + 1;
                f = f[..f.LastIndexOf('/')];
            }
        }

        var folderNodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);
        TreeNodeCollection FolderCollection(string folder)
        {
            folder = InfoBaseStore.NormalizeFolder(folder);
            if (folder == "/") return all.Nodes;
            if (folderNodes.TryGetValue(folder, out var existing)) return existing.Nodes;
            var parent = folder[..folder.LastIndexOf('/')];
            var coll = FolderCollection(parent.Length == 0 ? "/" : parent);
            var node = new TreeNode(folder[(folder.LastIndexOf('/') + 1)..]) { Tag = folder, Name = folder };
            coll.Add(node);
            folderNodes[folder] = node;
            return node.Nodes;
        }

        if (!filtering) // folders first (empty groups too), then bases — like the old StartManager and 1C itself
            foreach (var f in _store.AllFolders().OrderBy(f => f, StringComparer.InvariantCultureIgnoreCase)) FolderCollection(f);
        foreach (var b in shown
                     .OrderBy(b => InfoBaseStore.NormalizeFolder(b.Folder), StringComparer.InvariantCultureIgnoreCase)
                     .ThenBy(b => b.Name, StringComparer.InvariantCultureIgnoreCase))
        {
            FolderCollection(b.Folder).Add(BaseNode(b, ""));
        }

        foreach (TreeNode s in _tree.Nodes) if (_expanded.Contains(s.Name)) s.Expand();
        foreach (var fn in folderNodes.Values) if (filtering || _expanded.Contains(fn.Name)) fn.Expand();

        _tree.EndUpdate();
        _building = false;

        // Keep the list where it was (same first visible row); a new search starts from the top.
        var top = keepScroll && topKey != null ? FindNode(_tree.Nodes, n => NodeKey(n) == topKey) : null;
        if (top != null && top.IsVisible == false && top.Parent is { IsExpanded: false }) top = null;
        if (top != null) _tree.TopNode = top;
        else if (_tree.Nodes.Count > 0) _tree.TopNode = _tree.Nodes[0];
        TreeNode? toSelect = null;
        var wantKey = selectKey ?? (selectId == prevSelKey?.Split('|').Last() ? prevSelKey : null);
        if (wantKey != null) toSelect = FindNode(_tree.Nodes, n => NodeKey(n) == wantKey);
        if (toSelect == null && selectId != null) toSelect = FindNode(_tree.Nodes, n => n.Tag is InfoBase b && b.Id == selectId && n.IsVisible)
                                         ?? FindNode(_tree.Nodes, n => n.Tag is InfoBase b && b.Id == selectId);
        _tree.SelectedNode = toSelect ?? FindNode(_tree.Nodes, n => n.Tag is InfoBase);
        ShowDetails();
        MeasureSizes();
    }

    /// <summary>For off-screen renders: expand folders and select a base.</summary>
    internal void DemoSelect(string baseName, params string[] expandFolders)
    {
        foreach (var f in expandFolders) _expanded.Add(f);
        FixSplit();
        RebuildTree(_store.Bases.FirstOrDefault(b => b.Name == baseName)?.Id);
        _tree.Focus();
    }

    TreeNode BaseNode(InfoBase b, string context) => new(b.Name) { Tag = b, Name = context };

    RowIcon IconOf(InfoBase b) => _missing.Contains(b) ? RowIcon.Missing
        : b.IsServer ? RowIcon.ServerBase : b.IsWeb ? RowIcon.WebBase : RowIcon.FileBase;

    RowView? DescribeNode(TreeNode n)
    {
        switch (n.Tag)
        {
            case SectionTag s:
                return new RowView { Kind = RowKind.Section, Text = s.Title, Icon = s.Icon, Badge = s.Count.ToString() };
            case string folder:
                var c = _folderCounts.GetValueOrDefault(folder);
                return new RowView { Kind = RowKind.Folder, Icon = RowIcon.Folder, Text = n.Text, Badge = c > 0 ? "  " + c : null };
            case InfoBase b:
                var x = Extras(b);
                bool missing = _missing.Contains(b);
                var v = new RowView
                {
                    Kind = RowKind.Base,
                    Icon = n.Name == "fav" ? RowIcon.Star : IconOf(b),
                    Bold = n.Name == "fav" && !missing,
                    Text = b.Name,
                    Italic = missing,
                    Fore = missing ? Theme.Error : b.ReadOnly ? Theme.Dim : null,
                    Platform = b.Version,
                    PlatformNote = (b.Version.Length == 0 ? "авто" : "") + (x.Arch switch { Arch.X64 => "  x64", Arch.X86 => "  x86", _ => "" }),
                };
                if (x.LastLaunch is { } d)
                {
                    var today = DateTime.Today;
                    v.Date = d.Date == today ? d.ToString("HH:mm") : d.Date == today.AddDays(-1) ? "вчера" : d.ToString("dd.MM.yy");
                    v.DateRecent = today - d.Date < TimeSpan.FromDays(7);
                }
                if (missing) v.Size = "нет файла";
                else if (b.IsFile && _sizes.TryGetValue(b.ConnectParam("File") ?? "", out var size) && size >= 0) v.Size = FormatSize(size);
                return v;
        }
        return null;
    }

    static string FormatSize(long bytes) => bytes switch
    {
        < 1L << 20 => $"{Math.Max(1, bytes >> 10)} КБ",
        < 1L << 30 => $"{bytes / (double)(1L << 20):0.#} МБ",
        _ => $"{bytes / (double)(1L << 30):0.##} ГБ",
    };

    /// <summary>Sizes of 1Cv8.1CD files, read in the background (network folders can be slow).</summary>
    void MeasureSizes()
    {
        if (!_offscreen && !IsHandleCreated) return; // called again from Shown
        var dirs = _store.Bases.Where(b => b.IsFile && !_missing.Contains(b))
            .Select(b => b.ConnectParam("File") ?? "").Where(d => d.Length > 0 && !_sizes.ContainsKey(d) && _sizing.Add(d)).ToList();
        if (dirs.Count == 0) return;
        void Measure()
        {
            var found = new Dictionary<string, long>();
            foreach (var d in dirs)
            {
                long len = -1;
                try { var fi = new FileInfo(Path.Combine(d, "1Cv8.1CD")); if (fi.Exists) len = fi.Length; } catch { }
                found[d] = len;
            }
            void Apply()
            {
                foreach (var kv in found) { _sizes[kv.Key] = kv.Value; _sizing.Remove(kv.Key); }
                _tree.Invalidate();
            }
            if (_offscreen) Apply();
            else if (!IsDisposed) try { BeginInvoke(Apply); } catch (InvalidOperationException) { }
        }
        if (_offscreen) Measure(); else Task.Run(Measure);
    }

    static TreeNode? FindNode(TreeNodeCollection nodes, Func<TreeNode, bool> pred)
    {
        foreach (TreeNode n in nodes)
        {
            if (pred(n)) return n;
            var c = FindNode(n.Nodes, pred);
            if (c != null) return c;
        }
        return null;
    }

    void SelectFirstBase()
    {
        if (Selected == null) _tree.SelectedNode = FindNode(_tree.Nodes, n => n.Tag is InfoBase);
    }

    void ShowDetails()
    {
        if (_tree.SelectedNode?.Tag is string folder)
        {
            _details.Display(RowIcon.Folder, _tree.SelectedNode.Text, "Папка",
                new() { new("Баз в папке", _folderCounts.GetValueOrDefault(folder).ToString()), new("Путь", folder) });
            return;
        }
        if (Selected is not { } b) { _details.Clear("Выберите базу в списке"); return; }
        var x = Extras(b);
        var lines = new List<DetailsView.Line>();
        if (_missing.Contains(b)) lines.Add(new("Внимание", "Файл базы не найден: " + b.Location, Theme.Error));
        lines.Add(new(b.IsFile ? "Каталог" : b.IsServer ? "Сервер" : b.IsWeb ? "Адрес" : "Подключение", b.IsFile || b.IsServer || b.IsWeb ? b.Location : b.Connect));
        var client = b.Client switch
        {
            ClientKind.Thin => "тонкий клиент",
            ClientKind.Thick => x.ThickMode switch { ThickMode.Managed => "толстый клиент (УП)", ThickMode.Ordinary => "толстый клиент (ОП)", _ => "толстый клиент" },
            ClientKind.Web => "веб-клиент",
            _ => "клиент авто",
        };
        var arch = x.Arch switch { Arch.X64 => "x64", Arch.X86 => "x86", _ => "разрядность авто" };
        lines.Add(new("Платформа", $"{(string.IsNullOrEmpty(b.Version) ? "новейшая" : b.Version)}  ·  {arch}  ·  {client}"));
        try
        {
            var plan = Launcher.Build(b, x, LaunchMode.Enterprise, _platforms);
            lines.Add(new("Будет запущено", $"{plan.Platform}  →  {Path.GetFileName(plan.Exe)}"));
        }
        catch (LaunchException ex) { lines.Add(new("Будет запущено", ex.Message.Replace("\n", " "), Theme.Error)); }
        if (x.LastLaunch is { } d) lines.Add(new("Последний запуск", d.ToString("dd.MM.yyyy HH:mm")));
        if (x.PasswordNeedsReentry) lines.Add(new("Пароль", "не перенесён из старого StartManager — введите в свойствах базы", Theme.Warn));
        if (b.ReadOnly) lines.Add(new("Общий список", b.SourceFile + " (только чтение)", Theme.Dim));
        if (!string.IsNullOrWhiteSpace(x.Note)) lines.Add(new("Заметка", x.Note));
        _details.Display(IconOf(b), b.Name, b.KindText, lines);
    }

    void TreeKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter when e.Control && e.Shift: LaunchWithParams(); break;
            case Keys.Enter when e.Alt: EditBase(); break;
            case Keys.Enter when e.Control: Launch(LaunchMode.Designer); break;
            case Keys.Enter when e.Shift: LaunchWithLogin(); break;
            case Keys.Oemcomma when e.Control: ShowSettings(); break;
            case Keys.F8: ToggleFavorite(); break;
            case Keys.Enter: Launch(Selected != null ? Extras(Selected).DoubleClick : LaunchMode.Enterprise); break;
            case Keys.Insert: AddBase(); break;
            case Keys.F2: EditBase(); break;
            case Keys.Delete: DeleteBase(); break;
            default:
                return;
        }
        e.Handled = e.SuppressKeyPress = true;
    }

    void Launch(LaunchMode mode)
    {
        if (Selected is { } b) Launch(b, mode);
    }

    void LaunchWithParams()
    {
        if (Selected is not { } b) return;
        var x = Extras(b);
        using var f = new LaunchParamsForm(_settings, b.Name, x.ExtraArgs, launchMode: true, _platforms, x);
        var r = f.ShowDialog(this);
        SaveSettings(); // user's own keys
        if (r != DialogResult.OK) return;
        Launch(b, f.Mode, new LaunchOverrides(f.Parameters, f.Version, f.RunAsAdmin, f.ExternalProcessing));
    }

    void OpenListBackups()
    {
        using var f = new ListBackupForm(_store, _settings);
        f.ShowDialog(this);
        SaveSettings();
        if (f.Changed) Reload();
    }

    void SaveListCopy()
    {
        try
        {
            var s = ListBackup.Create(_store.UserFile, _settings, auto: false, comment: "");
            _status.Text = $"Копия списка сохранена: {Path.GetFileName(s.Path)} (баз: {s.BaseCount})";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void AutoSaveList()
    {
        try { ListBackup.AutoSave(_store.UserFile, _settings); }
        catch (Exception ex) { Log("ERROR list autosave: " + ex.Message); }
    }

    void Launch(InfoBase b, LaunchMode mode, LaunchOverrides? o = null)
    {
        var x = Extras(b);
        try
        {
            if (x.PasswordNeedsReentry)
            {
                var r = MessageBox.Show(this,
                    "Пароль для этой базы не был перенесён из старого StartManager.\nОткрыть параметры, чтобы ввести его?\n\n«Нет» — запустить без пароля.",
                    b.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.Yes) { EditBase(b); return; }
            }
            var plan = Launcher.Build(b, x, mode, _platforms, o);
            Launcher.Start(plan);
            x.LastLaunch = DateTime.Now;
            SaveSettings();
            Log($"RUN {mode} [{b.Name}] {plan.Exe} {plan.SafeArguments}");
            _status.Text = $"Запущено: {b.Name} — {plan.Platform} ({Path.GetFileName(plan.Exe)})";
            RebuildTree(b.Id);
            if (_settings.HideOnLaunch) HideToTray();
            else if (_settings.MinimizeOnLaunch) WindowState = FormWindowState.Minimized;
        }
        catch (LaunchException ex)
        {
            MessageBox.Show(this, ex.Message, b.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // UAC cancelled by user
        }
        catch (Exception ex)
        {
            Log($"ERROR launch [{b.Name}]: {ex}");
            MessageBox.Show(this, ex.Message, b.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void CopyCommandLine()
    {
        if (Selected is not { } b) return;
        try
        {
            var plan = Launcher.Build(b, Extras(b), LaunchMode.Enterprise, _platforms);
            Clipboard.SetText($"\"{plan.Exe}\" {plan.SafeArguments}");
            _status.Text = "Командная строка скопирована (пароли скрыты).";
        }
        catch (LaunchException ex) { MessageBox.Show(this, ex.Message, b.Name); }
    }

    void AddBase()
    {
        var folder = _tree.SelectedNode?.Tag as string ?? (Selected?.Folder);
        var x = new BaseExtras();
        using var f = new BaseEditForm(_store, null, x, _platforms, folder, _settings.BackupScripts, _settings);
        if (f.ShowDialog(this) != DialogResult.OK || f.ResultBase == null) return;
        _settings.Bases[f.ResultBase.Id] = x;
        SaveAll();
        RebuildTree(f.ResultBase.Id);
        UpdateStatus();
    }

    void EditBase()
    {
        if (Selected is { } b) EditBase(b);
    }

    void EditBase(InfoBase b)
    {
        var x = Extras(b);
        using var f = new BaseEditForm(_store, b, x, _platforms, null, _settings.BackupScripts, _settings);
        if (f.ShowDialog(this) != DialogResult.OK) { return; }
        SaveAll();
        RebuildTree(b.Id);
    }

    /// <summary>For live captures: open or close the 1С:Предприятие split button menu.</summary>
    internal void DemoLaunchMenu(bool open)
    {
        foreach (Control c in Controls)
            if (c is ToolStrip ts)
                foreach (ToolStripItem it in ts.Items)
                    if (it is ToolStripSplitButton sb) { if (open) sb.ShowDropDown(); else sb.HideDropDown(); return; }
    }

    /// <summary>For off-screen checks: delete without the confirmation box, report top/selected rows.</summary>
    internal string DemoDelete()
    {
        var before = $"top={_tree.TopNode?.Text} sel={_tree.SelectedNode?.Text}";
        DeleteBase(confirm: false);
        return before + "  ->  " + $"top={_tree.TopNode?.Text} sel={_tree.SelectedNode?.Text}";
    }

    void DeleteBase(bool confirm = true)
    {
        if (Selected is not { } b) return;
        if (b.ReadOnly) { MessageBox.Show(this, "База из общего списка, удалить её отсюда нельзя.", b.Name); return; }
        if (Extras(b).NoDelete)
        {
            MessageBox.Show(this, "Удаление этой базы из списка запрещено.\nСнимите запрет в свойствах базы (Прочие свойства).", b.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (confirm && MessageBox.Show(this, $"Удалить «{b.Name}» из списка баз?\n\nСама база (файлы/данные на сервере) не удаляется.",
                "Удаление", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        // Stay where we were: select the row above the deleted one (or below, or its folder).
        string? neighbour = null;
        if (_tree.SelectedNode is { } cur)
        {
            static bool Usable(TreeNode? n, InfoBase gone) => n != null && n.Tag is not SectionTag && !(n.Tag is InfoBase x && x == gone);
            var cand = cur.PrevVisibleNode;
            while (cand != null && cand.Tag is InfoBase pb && pb == b) cand = cand.PrevVisibleNode;
            if (!Usable(cand, b)) { cand = cur.NextVisibleNode; while (cand != null && cand.Tag is InfoBase nb && nb == b) cand = cand.NextVisibleNode; }
            if (!Usable(cand, b)) cand = cur.Parent is { Tag: string } ? cur.Parent : null;
            neighbour = NodeKey(cand);
        }
        _store.Remove(b);
        _settings.Bases.Remove(b.Id);
        SaveAll();
        RebuildTree(selectKey: neighbour);
        UpdateStatus();
    }

    /// <summary>Ways to start 1С:Предприятие: shared by the toolbar split button and the context menu.</summary>
    void FillLaunchMenu(ToolStripDropDown menu)
    {
        menu.Font = Font; // not the bold font of the toolbar button
        var bold = new Font(Font, FontStyle.Bold);
        menu.Items.Add(new ToolStripMenuItem("Запустить", null, (_, _) => Launch(LaunchMode.Enterprise)) { ShortcutKeyDisplayString = "Enter", Font = bold });
        menu.Items.Add(new ToolStripMenuItem("Запустить от имени администратора", null, (_, _) => LaunchWith(new LaunchOverrides(RunAsAdmin: true))));
        menu.Items.Add(new ToolStripMenuItem("Запустить с авторизацией…", null, (_, _) => LaunchWithLogin()) { ShortcutKeyDisplayString = "Shift+Enter" });
        menu.Items.Add(new ToolStripSeparator());
        var ordinary = new ToolStripMenuItem("Толстый клиент — обычное приложение", null, (_, _) => LaunchWith(new LaunchOverrides { Client = ClientKind.Thick, ThickMode = ThickMode.Ordinary }));
        menu.Items.Add(ordinary);
        menu.Items.Add(new ToolStripMenuItem("Толстый клиент — управляемое приложение", null, (_, _) => LaunchWith(new LaunchOverrides { Client = ClientKind.Thick, ThickMode = ThickMode.Managed })));
        menu.Items.Add(new ToolStripMenuItem("Тонкий клиент", null, (_, _) => LaunchWith(new LaunchOverrides { Client = ClientKind.Thin })));
        var web = new ToolStripMenuItem("Веб-клиент (в браузере)", null, (_, _) => LaunchWith(new LaunchOverrides { Client = ClientKind.Web }));
        menu.Items.Add(web);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Запуск с параметрами…", null, (_, _) => LaunchWithParams()) { ShortcutKeyDisplayString = "Ctrl+Shift+Enter" });
        menu.Opening += (_, _) =>
        {
            ordinary.Visible = Launcher.AllowOrdinary;
            web.Enabled = Selected is { IsWeb: true };
            web.ToolTipText = web.Enabled ? "" : "Только для баз, опубликованных на веб-сервере (ws=…)";
        };
    }

    void LaunchWith(LaunchOverrides o)
    {
        if (Selected is { } b) Launch(b, LaunchMode.Enterprise, o);
    }

    void LaunchWithLogin()
    {
        if (Selected is not { } b) return;
        var r = Prompt.Show(this, "Запуск с авторизацией — " + b.Name, ("Пользователь:", Extras(b).EnterpriseUser), ("Пароль:", ""));
        if (r == null) return;
        LaunchWith(new LaunchOverrides { User = r[0].Trim(), Password = r[1] });
    }

    void ShowBaseInfo()
    {
        if (Selected is not { } b) return;
        using var f = new BaseInfoForm(b, Extras(b), _platforms);
        f.ShowDialog(this);
    }

    void ToggleFavorite()
    {
        if (Selected is not { } b) return;
        var x = Extras(b);
        x.Favorite = !x.Favorite;
        SaveSettings();
        RebuildTree(b.Id);
    }

    void SaveAll()
    {
        AutoSaveList(); // copy of the list as it was before this change (skipped if already saved)
        try { _store.Save(); AutoSaveList(); }
        catch (Exception ex) { MessageBox.Show(this, $"Не удалось сохранить {_store.UserFile}:\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }
        SaveSettings();
    }

    void SaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { _status.Text = "Ошибка сохранения настроек: " + ex.Message; }
    }

    void FirstRunImport()
    {
        if (_settings.LegacyImportDone) return;
        if (LegacyImport.FindDefault() == null) { _settings.LegacyImportDone = true; SaveSettings(); return; }
        ImportLegacy(ask: true);
    }

    void ImportLegacy(bool ask)
    {
        var path = LegacyImport.FindDefault();
        if (path == null || ask)
        {
            if (path != null)
            {
                var r = MessageBox.Show(this,
                    $"Найдены настройки старого StartManager:\n{path}\n\nИмпортировать логины, хранилища, избранное и историю запусков?",
                    "Импорт", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.No) path = null;
            }
            if (path == null)
            {
                using var d = new OpenFileDialog { Filter = "StartManager 1.4|v8config.smc|Все файлы|*.*", Title = "Файл v8config.smc старого StartManager" };
                if (d.ShowDialog(this) != DialogResult.OK) { _settings.LegacyImportDone = true; SaveSettings(); return; }
                path = d.FileName;
            }
        }
        try
        {
            var res = LegacyImport.Import(path, _store, _settings, overwrite: true);
            SaveSettings();
            RebuildTree();
            MessageBox.Show(this,
                $"Импортировано баз: {res.Imported}\nПропущено (нет в ibases.v8i): {res.Skipped}" +
                (res.BackupScripts > 0 ? $"\nСценариев резервирования: {res.BackupScripts}" : "") +
                (res.PasswordsToReenter > 0 ? $"\n\nПароли не переносятся (у старой программы закрытый формат).\nБаз, где нужно заново ввести пароль: {res.PasswordsToReenter}" : ""),
                "Импорт завершён", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Ошибка импорта: " + ex.Message, "Импорт", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void OpenBackup(bool copies)
    {
        if (Selected is not { } b) { MessageBox.Show(this, "Выберите базу в списке.", Text); return; }
        using var f = new BackupForm(b, Extras(b), _settings, _platforms, SaveSettings, copies);
        f.ShowDialog(this);
    }

    void EditScripts()
    {
        using var f = new BackupScriptsForm(_settings);
        if (f.ShowDialog(this) == DialogResult.OK) SaveSettings();
    }

    void OpenScan()
    {
        using var f = new ScanForm(_store, _settings);
        f.ShowDialog(this);
        if (f.Added > 0) SaveAll();
        else SaveSettings(); // remembered search folders
        RebuildTree();
    }

    void OpenCache()
    {
        using var f = new CacheForm(_store, Selected?.Id);
        f.ShowDialog(this);
    }

    void QuickCache(bool program, bool user)
    {
        if (Selected is not { } b) { MessageBox.Show(this, "Выберите базу в списке.", Text); return; }
        CacheForm.QuickClear(this, b, program, user);
    }

    async Task CheckUpdates(bool manual)
    {
        try
        {
            var u = await Updater.CheckAsync();
            _settings.LastUpdateCheck = DateTime.Now;
            SaveSettings();
            _update = u;
            _updateBtn.Visible = u != null;
            if (u != null)
            {
                _updateBtn.Text = $"⬆ Обновить до {u.Tag}";
                _updateBtn.ToolTipText = $"Сейчас {Updater.CurrentText}. Доступна {u.Tag} — нажмите, чтобы установить.";
                _status.Text = $"Доступна новая версия {u.Tag} (сейчас {Updater.CurrentText}).";
                if (manual) await InstallUpdate(u);
            }
            else if (manual)
                MessageBox.Show(this, $"У вас последняя версия ({Updater.CurrentText}).", "Обновление", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("update check: " + ex.Message);
            if (manual) MessageBox.Show(this, "Не удалось проверить обновления:\n" + ex.Message, "Обновление", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    async Task InstallUpdate(UpdateInfo u)
    {
        if (_updating) return;
        var notes = u.Notes.Length > 600 ? u.Notes[..600] + "…" : u.Notes;
        if (MessageBox.Show(this,
                $"Установить версию {u.Tag}? Сейчас {Updater.CurrentText}.\n\n{notes}\n\nПрограмма скачает {Backup.FormatSize(u.Size)} и перезапустится.",
                "Обновление", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _updating = true;
        _updateBtn.Enabled = false;
        try
        {
            var exe = await Updater.DownloadAndReplaceAsync(u, new Progress<int>(p => _status.Text = $"Скачивание обновления {u.Tag}: {p}%"));
            Log($"UPDATE {Updater.CurrentText} -> {u.Tag}");
            Process.Start(new ProcessStartInfo(exe, "--after-update") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! });
            _reallyExit = true;
            Close();
        }
        catch (Exception ex)
        {
            Log("update failed: " + ex);
            MessageBox.Show(this, "Обновление не установлено:\n" + ex.Message + $"\n\nМожно скачать вручную: {Updater.ReleasesPage}", "Обновление",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { _updating = false; _updateBtn.Enabled = true; }
    }

    void ShowSettings()
    {
        using var f = new SettingsForm(_settings, ShowPlatforms, () => ImportLegacy(ask: true), async () => await CheckUpdates(manual: true));
        if (f.ShowDialog(this) != DialogResult.OK) return;
        SaveSettings();
        ShowDetails();
    }

    void ShowPlatforms()
    {
        using var f = new PlatformsForm(_settings);
        if (f.ShowDialog(this) != DialogResult.OK || !f.Changed) return;
        SaveSettings();
        Reload();
    }

    void HideToTray()
    {
        Hide();
        ShowInTaskbar = false;
    }

    void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        _tree.Focus();
    }

    void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_reallyExit && _settings.MinimizeToTrayOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _settings.WindowBounds = new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height };
        SaveSettings();
        _tray.Visible = false;
    }

    /// <summary>Called when a second copy of the app is started.</summary>
    public void BringToFront2() => RestoreFromTray();

    void Log(string line)
    {
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(_settings.FilePath)!, "startmanager.log");
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch { }
    }
}
