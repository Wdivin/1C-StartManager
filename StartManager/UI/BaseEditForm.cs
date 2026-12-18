using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Infobase properties, laid out like StartManager 1.4: name on top, sections on the left.
/// Core fields go to ibases.v8i, the rest to StartManager settings.
/// </summary>
public sealed class BaseEditForm : Form
{
    readonly InfoBaseStore _store;
    readonly InfoBase? _base;
    readonly BaseExtras _x;
    readonly IReadOnlyList<Platform> _platforms;
    readonly AppSettings? _settings;

    readonly TextBox _name = new() { Dock = DockStyle.Fill };
    readonly ComboBox _folder = new() { Dock = DockStyle.Fill };
    readonly TextBox _note = new() { Dock = DockStyle.Fill, Multiline = true, Height = 48, ScrollBars = ScrollBars.Vertical };
    readonly RadioButton _rbVersion = new() { Text = "Версия платформы:", AutoSize = true, Checked = true };
    readonly RadioButton _rbExe = new() { Text = "Исполняемый файл:", AutoSize = true };
    readonly VersionCombo _version = new() { Dock = DockStyle.Fill };
    readonly TextBox _exe = new() { Dock = DockStyle.Fill };
    readonly ComboBox _arch = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ComboBox _client = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox _admin = new() { Text = "Запуск от имени администратора", AutoSize = true };
    readonly TextBox _extra = new() { Dock = DockStyle.Fill };
    readonly TextBox _epf = new() { Dock = DockStyle.Fill };

    readonly RadioButton _rbFile = new() { Text = "Компьютер или локальная сеть", AutoSize = true, Checked = true };
    readonly RadioButton _rbServer = new() { Text = "На сервере 1С:Предприятия", AutoSize = true };
    readonly RadioButton _rbWeb = new() { Text = "На web-сервере", AutoSize = true };
    readonly TextBox _filePath = new() { Dock = DockStyle.Fill };
    readonly TextBox _srvr = new() { Dock = DockStyle.Fill };
    readonly TextBox _ref = new() { Dock = DockStyle.Fill };
    readonly TextBox _url = new() { Dock = DockStyle.Fill };

    readonly CheckBox _osAuth = new() { Text = "Аутентификация Windows (/WA+)", AutoSize = true };
    readonly CheckBox _entLogin = new() { Text = "Логин для режима «1С:Предприятие»", AutoSize = true };
    readonly TextBox _entUser = new() { Dock = DockStyle.Fill };
    readonly TextBox _entPwd = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    readonly CheckBox _cfgLogin = new() { Text = "Логин для режима «Конфигуратор»", AutoSize = true };
    readonly TextBox _cfgUser = new() { Dock = DockStyle.Fill };
    readonly TextBox _cfgPwd = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    readonly CheckBox _storage = new() { Text = "Подключать хранилище конфигурации (Конфигуратор)", AutoSize = true };
    readonly TextBox _storDir = new() { Dock = DockStyle.Fill };
    readonly TextBox _storUser = new() { Dock = DockStyle.Fill };
    readonly TextBox _storPwd = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };

    readonly TextBox _bkFolder = new() { Dock = DockStyle.Fill };
    readonly TextBox _bkPrefix = new() { Dock = DockStyle.Fill };
    readonly ComboBox _bkScript = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly IReadOnlyList<BackupScript> _scripts;

    readonly CheckBox _noDelete = new() { Text = "Запретить удаление из списка баз", AutoSize = true };
    readonly CheckBox _fav = new() { Text = "В избранном", AutoSize = true };
    readonly ComboBox _dbl = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };

    readonly ListBox _nav = new() { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.FixedSingle, ItemHeight = 28, DrawMode = DrawMode.OwnerDrawFixed };
    readonly Panel _pageHost = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = SystemColors.Window };
    readonly List<Control> _pages = new();

    // Passwords are shown as a placeholder; only re-saved when the user types a new one.
    const string Unchanged = "\u0001unchanged";
    static readonly Color Accent = Color.FromArgb(40, 110, 170);

    public BaseEditForm(InfoBaseStore store, InfoBase? b, BaseExtras x, IReadOnlyList<Platform> platforms, string? defaultFolder,
        IReadOnlyList<BackupScript>? scripts = null, AppSettings? settings = null, int page = 0)
    {
        _scripts = scripts ?? Array.Empty<BackupScript>();
        _settings = settings;
        _store = store; _base = b; _x = x; _platforms = platforms;
        Text = b == null ? "Новая информационная база" : "Свойства информационной базы";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(780, 690);
        MinimumSize = new Size(660, 560);
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false;
        MinimizeBox = false;

        // Name on top
        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 46, ColumnCount = 2, Padding = new Padding(12, 10, 12, 4) };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.Controls.Add(new Label { Text = "Наименование", AutoSize = true, Margin = new Padding(3, 6, 3, 3), Font = new Font(Font, FontStyle.Underline) });
        top.Controls.Add(_name);

        AddPage("1. Сведения", InfoPage());
        AddPage("2. Подключение", ConnectionPage());
        AddPage("3. Аутентификация", AuthPage());
        AddPage("4. Резервное копирование", BackupPage());
        AddPage("5. Прочие свойства", OtherPage());
        _nav.DrawItem += DrawNav;
        _nav.SelectedIndexChanged += (_, _) => ShowPage(_nav.SelectedIndex);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(10, 4, 10, 4) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _nav.Margin = new Padding(0, 0, 8, 0);
        _pageHost.Margin = Padding.Empty;
        body.Controls.Add(_nav);
        body.Controls.Add(_pageHost);

        var source = new Label
        {
            Text = b?.SourceFile ?? store.UserFile, Dock = DockStyle.Bottom, Height = 22, ForeColor = SystemColors.GrayText,
            Padding = new Padding(12, 2, 0, 0), AutoEllipsis = true,
        };

        var ok = new Button { Text = "Сохранить", Width = 130, Height = 30 };
        var cancel = new Button { Text = "Закрыть", DialogResult = DialogResult.Cancel, Width = 100, Height = 30 };
        ok.Click += (_, _) => { if (Commit()) DialogResult = DialogResult.OK; };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 46, Padding = new Padding(8, 6, 8, 6) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        AcceptButton = ok;
        CancelButton = cancel;

        Controls.Add(body);
        Controls.Add(top);
        Controls.Add(source);
        Controls.Add(buttons);

        Fill(defaultFolder);
        if (b?.ReadOnly == true)
        {
            _name.ReadOnly = true;
            _pages[1].Enabled = false;
            source.Text = "Из общего списка (только чтение): " + b.SourceFile;
        }
        _nav.SelectedIndex = Math.Clamp(page, 0, _pages.Count - 1);
    }

    // ---------- layout helpers ----------

    void AddPage(string title, Control page)
    {
        page.Dock = DockStyle.Fill;
        page.Visible = false;
        _pages.Add(page);
        _pageHost.Controls.Add(page);
        _nav.Items.Add(title);
    }

    void ShowPage(int i)
    {
        for (int k = 0; k < _pages.Count; k++) _pages[k].Visible = k == i;
    }

    void DrawNav(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(sel ? Color.FromArgb(225, 232, 242) : SystemColors.Window)) e.Graphics.FillRectangle(bg, e.Bounds);
        if (sel) using (var p = new Pen(Color.FromArgb(160, 180, 205))) e.Graphics.DrawRectangle(p, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
        TextRenderer.DrawText(e.Graphics, _nav.Items[e.Index].ToString(), Font, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
            SystemColors.ControlText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }

    static TableLayoutPanel Grid()
    {
        var t = new TableLayoutPanel { ColumnCount = 2, Padding = new Padding(12, 8, 12, 8), AutoScroll = true, BackColor = SystemColors.Window };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    static void Header(TableLayoutPanel t, string text)
    {
        var p = new Panel { Height = 30, Dock = DockStyle.Fill, Margin = new Padding(0, t.Controls.Count == 0 ? 0 : 10, 0, 4) };
        var l = new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = Accent, Location = new Point(0, 2) };
        var line = new Label { BorderStyle = BorderStyle.Fixed3D, Height = 2, Dock = DockStyle.Bottom };
        p.Controls.Add(l);
        p.Controls.Add(line);
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(p);
        t.SetColumnSpan(p, 2);
    }

    static void Row(TableLayoutPanel t, string label, Control c) => Row(t, new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(3, 7, 3, 3) }, c);

    static void Row(TableLayoutPanel t, Control label, Control c)
    {
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(label);
        t.Controls.Add(c);
    }

    static void Full(TableLayoutPanel t, Control c, int indent = 0)
    {
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (indent > 0) c.Margin = new Padding(indent, c.Margin.Top, c.Margin.Right, c.Margin.Bottom);
        t.Controls.Add(c);
        t.SetColumnSpan(c, 2);
    }

    static Label Hint(string text, int left = 3) => new()
    {
        Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(left, 0, 3, 6), MaximumSize = new Size(500, 0),
    };

    static Control WithButton(Control box, string text, Action onClick, string? tip = null)
    {
        var p = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Height = 30, Margin = Padding.Empty };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        p.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var b = new Button { Text = text, Width = 34, Height = 25, Margin = new Padding(3, 2, 0, 0) };
        if (tip != null) new ToolTip().SetToolTip(b, tip);
        b.Click += (_, _) => onClick();
        p.Controls.Add(box);
        p.Controls.Add(b);
        return p;
    }

    string? PickFolder(string current)
    {
        return FolderPicker.Pick(this, current);
    }

    // ---------- pages ----------

    Control InfoPage()
    {
        var t = Grid();
        Header(t, "Сведения");
        Row(t, "Комментарий:", _note);
        Row(t, "Папка в списке:", _folder);

        Header(t, "Используемая платформа");
        Row(t, _rbVersion, _version);
        Full(t, Hint("Пусто — самая новая (или та, что 1С запомнила для базы). «8.5» — новейшая 8.5.x, «8.3.24» — новейшая 8.3.24.x.", 178));
        Row(t, _rbExe, WithButton(_exe, "...", () =>
        {
            using var d = new OpenFileDialog { Filter = "1С:Предприятие (1cv8*.exe)|1cv8*.exe|Все программы|*.exe", FileName = _exe.Text };
            if (d.ShowDialog(this) == DialogResult.OK) { _exe.Text = d.FileName; _rbExe.Checked = true; }
        }));
        Row(t, "Разрядность:", _arch);
        Row(t, "Режим клиента:", _client);

        Header(t, "Параметры запуска");
        Full(t, _admin);
        Row(t, "Доп. параметры:", WithButton(_extra, "...", EditParams, "Конструктор параметров запуска"));
        Row(t, "Внешняя обработка:", WithButton(_epf, "...", () =>
        {
            using var d = new OpenFileDialog { Filter = "Внешние обработки и отчёты|*.epf;*.erf|Все файлы|*.*", FileName = _epf.Text };
            if (d.ShowDialog(this) == DialogResult.OK) _epf.Text = d.FileName;
        }));
        Full(t, Hint("Обработка открывается при запуске 1С:Предприятия (/Execute).", 178));

        _rbVersion.CheckedChanged += (_, _) => UpdatePlatform();
        _rbExe.CheckedChanged += (_, _) => UpdatePlatform();
        return t;
    }

    Control ConnectionPage()
    {
        var t = Grid();
        Header(t, "Размещение информационной базы");
        var kinds = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        kinds.Controls.AddRange(new Control[] { _rbFile, _rbServer, _rbWeb });
        Full(t, kinds);

        Header(t, "Параметры подключения");
        Row(t, "Каталог базы:", WithButton(_filePath, "...", () => { if (PickFolder(_filePath.Text) is { } p) _filePath.Text = p; }));
        Row(t, "Кластер серверов:", _srvr);
        Row(t, "Имя базы в кластере:", _ref);
        Row(t, "Адрес (URL):", _url);
        foreach (var rb in new[] { _rbFile, _rbServer, _rbWeb }) rb.CheckedChanged += (_, _) => UpdateKind();
        return t;
    }

    Control AuthPage()
    {
        var t = Grid();
        Header(t, "Параметры аутентификации");
        Full(t, _osAuth);
        Full(t, _entLogin);
        Row(t, "      Пользователь:", _entUser);
        Row(t, "      Пароль:", _entPwd);
        Full(t, _cfgLogin);
        Row(t, "      Пользователь:", _cfgUser);
        Row(t, "      Пароль:", _cfgPwd);
        if (_x.PasswordNeedsReentry)
            Full(t, new Label
            {
                Text = "⚠ Пароли из старого StartManager не переносятся (закрытый формат) — введите их заново.",
                AutoSize = true, ForeColor = Color.DarkOrange, MaximumSize = new Size(480, 0), Margin = new Padding(3, 6, 3, 3),
            });

        Header(t, "Хранилище конфигурации");
        Full(t, _storage);
        Row(t, "      Каталог / адрес:", WithButton(_storDir, "...", () => { if (PickFolder(_storDir.Text) is { } p) _storDir.Text = p; }));
        Row(t, "      Пользователь:", _storUser);
        Row(t, "      Пароль:", _storPwd);
        foreach (var c in new[] { _osAuth, _entLogin, _cfgLogin, _storage }) c.CheckedChanged += (_, _) => UpdateAccess();
        return t;
    }

    Control BackupPage()
    {
        var t = Grid();
        Header(t, "Резервное копирование");
        Row(t, "Каталог копий:", WithButton(_bkFolder, "...", () => { if (PickFolder(_bkFolder.Text) is { } p) _bkFolder.Text = p; }));
        Row(t, "Префикс имени:", _bkPrefix);
        Row(t, "Сценарий по умолчанию:", _bkScript);
        Full(t, Hint("Каталог используется сценариями, у которых каталог назначения не указан.\n" +
                     "Префикс подставляется в шаблон имени файла вместо {Prefix}.", 3));
        return t;
    }

    Control OtherPage()
    {
        var t = Grid();
        Header(t, "Разрешения");
        Full(t, _noDelete);
        Header(t, "Прочее");
        Full(t, _fav);
        Row(t, "Двойной щелчок:", _dbl);
        return t;
    }

    void EditParams()
    {
        var s = _settings ?? new AppSettings();
        using var f = new LaunchParamsForm(s, _name.Text.Trim().Length > 0 ? _name.Text.Trim() : "Новая база", _extra.Text, launchMode: false);
        if (f.ShowDialog(this) == DialogResult.OK) _extra.Text = f.Parameters;
        // Custom keys are part of the settings: they are saved together with the base.
    }

    // ---------- data ----------

    void Fill(string? defaultFolder)
    {
        _folder.Items.AddRange(_store.AllFolders().Cast<object>().ToArray());
        if (!_folder.Items.Contains("/")) _folder.Items.Insert(0, "/");

        _version.Fill(_platforms);

        _arch.Items.AddRange(new object[] { "Авто (предпочитать x64)", "x64", "x86 (32 бит)" });
        _client.Items.Add(new ClientChoice("Автоматический", ClientKind.Auto, ThickMode.Default));
        _client.Items.Add(new ClientChoice("Тонкий клиент", ClientKind.Thin, ThickMode.Default));
        _client.Items.Add(new ClientChoice("Толстый клиент", ClientKind.Thick, ThickMode.Default));
        _client.Items.Add(new ClientChoice("Толстый клиент (управляемое приложение)", ClientKind.Thick, ThickMode.Managed));
        if (Launcher.AllowOrdinary) _client.Items.Add(new ClientChoice("Толстый клиент (обычное приложение)", ClientKind.Thick, ThickMode.Ordinary));
        _client.Items.Add(new ClientChoice("Веб-клиент (в браузере)", ClientKind.Web, ThickMode.Default));
        _dbl.Items.AddRange(new object[] { "1С:Предприятие", "Конфигуратор" });

        if (_base != null)
        {
            _name.Text = _base.Name;
            _folder.Text = InfoBaseStore.NormalizeFolder(_base.Folder);
            if (_base.IsServer) { _rbServer.Checked = true; _srvr.Text = _base.ConnectParam("Srvr"); _ref.Text = _base.ConnectParam("Ref"); }
            else if (_base.IsWeb) { _rbWeb.Checked = true; _url.Text = _base.ConnectParam("ws"); }
            else { _rbFile.Checked = true; _filePath.Text = _base.ConnectParam("File"); }
            _version.Text = _base.Version;
            var mode = _base.Client == ClientKind.Thick ? _x.ThickMode : ThickMode.Default;
            if (mode == ThickMode.Ordinary && !Launcher.AllowOrdinary) mode = ThickMode.Default; // ordinary mode switched off in settings
            _client.SelectedItem = _client.Items.Cast<ClientChoice>().FirstOrDefault(c => c.Kind == _base.Client && c.Mode == mode) ?? _client.Items[0];
        }
        else
        {
            _folder.Text = defaultFolder ?? "/";
            _client.SelectedIndex = 0;
        }
        _arch.SelectedIndex = (int)_x.Arch;
        _exe.Text = _x.ExePath;
        if (_x.ExePath.Length > 0) _rbExe.Checked = true;

        _osAuth.Checked = _x.OsAuthentication;
        _entLogin.Checked = _x.UseEnterpriseLogin; _entUser.Text = _x.EnterpriseUser;
        _cfgLogin.Checked = _x.UseDesignerLogin; _cfgUser.Text = _x.DesignerUser;
        _storage.Checked = _x.UseStorage; _storDir.Text = _x.StorageDir; _storUser.Text = _x.StorageUser;
        _entPwd.Text = string.IsNullOrEmpty(_x.EnterprisePassword) ? "" : Unchanged;
        _cfgPwd.Text = string.IsNullOrEmpty(_x.DesignerPassword) ? "" : Unchanged;
        _storPwd.Text = string.IsNullOrEmpty(_x.StoragePassword) ? "" : Unchanged;

        _extra.Text = _x.ExtraArgs;
        _epf.Text = _x.ExternalProcessing;
        _admin.Checked = _x.RunAsAdmin;
        _fav.Checked = _x.Favorite;
        _noDelete.Checked = _x.NoDelete;
        _dbl.SelectedIndex = (int)_x.DoubleClick;
        _note.Text = _x.Note;
        _bkFolder.Text = _x.BackupFolder;
        _bkPrefix.Text = _x.BackupPrefix;
        _bkScript.Items.Add("(не выбран)");
        foreach (var s in _scripts) _bkScript.Items.Add(s);
        var cur = _scripts.FirstOrDefault(s => s.Id == _x.BackupScriptId);
        _bkScript.SelectedItem = cur != null ? cur : (object)"(не выбран)";
        UpdateKind();
        UpdateAccess();
        UpdatePlatform();
    }

    void UpdatePlatform()
    {
        _version.Enabled = _rbVersion.Checked;
        _exe.Parent!.Enabled = _rbExe.Checked;
        _arch.Enabled = _rbVersion.Checked;
    }

    void UpdateKind()
    {
        _filePath.Parent!.Enabled = _rbFile.Checked;
        _srvr.Enabled = _ref.Enabled = _rbServer.Checked;
        _url.Enabled = _rbWeb.Checked;
    }

    void UpdateAccess()
    {
        bool os = _osAuth.Checked;
        _entLogin.Enabled = _cfgLogin.Enabled = !os;
        _entUser.Enabled = _entPwd.Enabled = !os && _entLogin.Checked;
        _cfgUser.Enabled = _cfgPwd.Enabled = !os && _cfgLogin.Checked;
        _storDir.Parent!.Enabled = _storUser.Enabled = _storPwd.Enabled = _storage.Checked;
    }

    bool Commit()
    {
        string connect;
        if (_rbFile.Checked)
        {
            if (string.IsNullOrWhiteSpace(_filePath.Text)) return Fail("Укажите каталог базы.", 1);
            connect = ConnectionString.File(_filePath.Text.Trim());
        }
        else if (_rbServer.Checked)
        {
            if (string.IsNullOrWhiteSpace(_srvr.Text) || string.IsNullOrWhiteSpace(_ref.Text)) return Fail("Укажите кластер и имя базы.", 1);
            connect = ConnectionString.Server(_srvr.Text.Trim(), _ref.Text.Trim());
        }
        else
        {
            if (string.IsNullOrWhiteSpace(_url.Text)) return Fail("Укажите адрес web-сервера.", 1);
            connect = ConnectionString.Web(_url.Text.Trim());
        }
        var name = _name.Text.Trim();
        if (name.Length == 0) return Fail("Укажите наименование.", -1);
        var exe = _rbExe.Checked ? _exe.Text.Trim().Trim('"') : "";
        if (_rbExe.Checked && !File.Exists(exe)) return Fail("Исполняемый файл не найден:\n" + exe, 0);

        if (_base == null || !_base.ReadOnly)
        {
            var b = _base ?? _store.Add(name, connect, InfoBaseStore.NormalizeFolder(_folder.Text));
            b.Name = name;
            // Keep the original connect string when the user didn't change the target (preserves extra params like Usr=).
            if (_base == null || !SameTarget(_base, connect)) b.Connect = connect;
            b.Folder = InfoBaseStore.NormalizeFolder(_folder.Text);
            b.Version = _rbVersion.Checked ? _version.Text.Trim() : b.Version;
            var choice = _client.SelectedItem as ClientChoice ?? (ClientChoice)_client.Items[0];
            b.Client = choice.Kind;
            // A base set to "ordinary" keeps it while that mode is hidden, unless the user picked something else.
            if (!(choice.Kind == ClientKind.Thick && choice.Mode == ThickMode.Default && _x.ThickMode == ThickMode.Ordinary && !Launcher.AllowOrdinary))
                _x.ThickMode = choice.Mode;
            ResultBase = b;
        }
        else ResultBase = _base;

        _x.ExePath = exe;
        _x.Arch = (Arch)Math.Max(0, _arch.SelectedIndex);
        _x.OsAuthentication = _osAuth.Checked;
        _x.UseEnterpriseLogin = _entLogin.Checked; _x.EnterpriseUser = _entUser.Text.Trim();
        _x.UseDesignerLogin = _cfgLogin.Checked; _x.DesignerUser = _cfgUser.Text.Trim();
        _x.UseStorage = _storage.Checked; _x.StorageDir = _storDir.Text.Trim(); _x.StorageUser = _storUser.Text.Trim();
        bool pwdTyped = false;
        if (_entPwd.Text != Unchanged) { _x.EnterprisePassword = Secret.Protect(_entPwd.Text); pwdTyped = true; }
        if (_cfgPwd.Text != Unchanged) { _x.DesignerPassword = Secret.Protect(_cfgPwd.Text); pwdTyped = true; }
        if (_storPwd.Text != Unchanged) { _x.StoragePassword = Secret.Protect(_storPwd.Text); pwdTyped = true; }
        if (pwdTyped && (_entPwd.Text.Length > 0 || _cfgPwd.Text.Length > 0 || _storPwd.Text.Length > 0)) _x.PasswordNeedsReentry = false;
        _x.ExtraArgs = _extra.Text.Trim();
        _x.ExternalProcessing = _epf.Text.Trim().Trim('"');
        _x.RunAsAdmin = _admin.Checked;
        _x.Favorite = _fav.Checked;
        _x.NoDelete = _noDelete.Checked;
        _x.DoubleClick = (LaunchMode)Math.Max(0, _dbl.SelectedIndex);
        _x.Note = _note.Text;
        _x.BackupFolder = _bkFolder.Text.Trim();
        _x.BackupPrefix = _bkPrefix.Text.Trim();
        _x.BackupScriptId = (_bkScript.SelectedItem as BackupScript)?.Id ?? "";
        return true;
    }

    static bool SameTarget(InfoBase b, string newConnect)
    {
        string[] keys = { "file", "srvr", "ref", "ws" };
        string Key(string c) => string.Join("|", ConnectionString.Parse(c)
            .Where(p => keys.Contains(p.Key.ToLowerInvariant()))
            .Select(p => p.Key.ToLowerInvariant() + "=" + p.Value.ToLowerInvariant()));
        return Key(b.Connect) == Key(newConnect);
    }

    bool Fail(string msg, int page)
    {
        if (page >= 0) _nav.SelectedIndex = page;
        MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    public InfoBase? ResultBase { get; private set; }

    /// <summary>Renders the form to a PNG without showing it on screen (used by --render for layout checks).</summary>
    public void RenderPages(string dir, string prefix)
    {
        CreateControl();
        PerformLayout();
        for (int i = 0; i < _pages.Count; i++)
        {
            _nav.SelectedIndex = i;
            Application.DoEvents();
            UiRender.Save(this, Path.Combine(dir, $"{prefix}_{i + 1}.png"));
        }
    }
}

sealed record ClientChoice(string Text, ClientKind Kind, ThickMode Mode)
{
    public override string ToString() => Text;
}
