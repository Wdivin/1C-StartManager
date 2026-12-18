using System.Diagnostics;
using StartManager.Core;

namespace StartManager.UI;

/// <summary>Backup of one base by a scenario, and the list of existing copies with restore.</summary>
public sealed class BackupForm : Form
{
    readonly InfoBase _b;
    readonly BaseExtras _x;
    readonly AppSettings _settings;
    readonly IReadOnlyList<Platform> _platforms;
    readonly Action _saveSettings;

    readonly ComboBox _script = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly Label _info = new() { Dock = DockStyle.Fill, AutoSize = false, Height = 64, ForeColor = SystemColors.GrayText };
    readonly TextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9f), BackColor = SystemColors.Window };
    readonly Button _run = new() { Text = "Выполнить", Width = 120 };
    readonly Button _cancel = new() { Text = "Отменить", Width = 120, Enabled = false };
    readonly ListView _copies = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
    readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    CancellationTokenSource? _cts;

    public BackupForm(InfoBase b, BaseExtras x, AppSettings settings, IReadOnlyList<Platform> platforms, Action saveSettings, bool openCopies)
    {
        _b = b; _x = x; _settings = settings; _platforms = platforms; _saveSettings = saveSettings;
        Text = $"Резервирование: {b.Name}";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(760, 560);
        MinimumSize = new Size(600, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        _tabs.TabPages.Add(DumpTab());
        _tabs.TabPages.Add(CopiesTab());
        Controls.Add(_tabs);
        if (openCopies) _tabs.SelectedIndex = 1;

        _script.Items.AddRange(_settings.BackupScripts.Cast<object>().ToArray());
        var def = _settings.BackupScripts.FirstOrDefault(s => s.Id == x.BackupScriptId)
                  ?? _settings.BackupScripts.FirstOrDefault(s => !s.NeedsFileBase || b.IsFile);
        if (def != null) _script.SelectedItem = def;
        _script.SelectedIndexChanged += (_, _) => ShowInfo();
        ShowInfo();
        LoadCopies();

        FormClosing += (_, e) =>
        {
            if (_cts != null && MessageBox.Show(this, "Операция ещё выполняется. Прервать?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) e.Cancel = true;
            else _cts?.Cancel();
        };
    }

    TabPage DumpTab()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(10) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = "Сценарий:", AutoSize = true, Margin = new Padding(3, 7, 3, 3) }, 0, 0);
        t.Controls.Add(_script, 1, 0);
        t.Controls.Add(_info, 0, 1); t.SetColumnSpan(_info, 2);
        t.Controls.Add(_log, 0, 2); t.SetColumnSpan(_log, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        var openDir = new Button { Text = "Открыть папку", Width = 130 };
        openDir.Click += (_, _) => OpenTargetFolder();
        buttons.Controls.AddRange(new Control[] { _cancel, _run, openDir });
        t.Controls.Add(buttons, 0, 3); t.SetColumnSpan(buttons, 2);
        _run.Click += async (_, _) => await RunBackup();
        _cancel.Click += (_, _) => _cts?.Cancel();
        return new TabPage("Выгрузка") { Controls = { t } };
    }

    TabPage CopiesTab()
    {
        _copies.Columns.Add("Файл", 360);
        _copies.Columns.Add("Дата", 130);
        _copies.Columns.Add("Размер", 90, HorizontalAlignment.Right);
        _copies.Columns.Add("Папка", 300);
        var p = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        var restore = new Button { Text = "Восстановить…", Width = 130 };
        var refresh = new Button { Text = "Обновить", Width = 100 };
        var show = new Button { Text = "Показать в папке", Width = 140 };
        restore.Click += async (_, _) => await RestoreSelected();
        refresh.Click += (_, _) => LoadCopies();
        show.Click += (_, _) =>
        {
            if (_copies.SelectedItems.Count > 0 && _copies.SelectedItems[0].Tag is BackupFile f)
                Process.Start("explorer.exe", $"/select,\"{f.Path}\"");
        };
        _copies.DoubleClick += (_, _) => show.PerformClick();
        buttons.Controls.AddRange(new Control[] { restore, refresh, show });
        p.Controls.Add(_copies);
        p.Controls.Add(buttons);
        return new TabPage("Список копий / восстановление") { Controls = { p } };
    }

    BackupScript? Script => _script.SelectedItem as BackupScript;

    string DefaultFolder => _settings.DefaultBackupFolder;

    void ShowInfo()
    {
        if (Script is not { } s) { _info.Text = "Нет сценариев. Создайте их в «Резервирование → Сценарии»."; _run.Enabled = false; return; }
        var targets = Backup.ResolveTargets(s, _x, DefaultFolder);
        var name = Backup.ExpandName(s.FileNameTemplate, _b, _x, s, DateTime.Now) + s.Extension;
        var problems = new List<string>();
        if (targets.Count == 0) problems.Add("⚠ Не задан каталог: укажите его в параметрах базы (вкладка «Резервирование») или в сценарии.");
        if (s.NeedsFileBase && !_b.IsFile) problems.Add("⚠ Сценарий только для файловых баз.");
        _info.Text = (s.Description.Length > 0 ? s.Description + "\n" : "") +
                     $"Файл: {name}\nКуда: {(targets.Count == 0 ? "—" : string.Join("; ", targets))}" +
                     (problems.Count > 0 ? "\n" + string.Join(" ", problems) : "");
        _run.Enabled = problems.Count == 0 && _cts == null;
    }

    void Log(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(line)); return; }
        _log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}{Environment.NewLine}");
    }

    async Task RunBackup()
    {
        if (Script is not { } s) return;
        if (s.Format is BackupFormat.Dt or BackupFormat.Cf && _x.PasswordNeedsReentry)
            Log("⚠ Пароль для Конфигуратора не задан (не перенесён из старой версии) — 1С может не пустить.");
        _cts = new CancellationTokenSource();
        SetBusy(true);
        var backup = new Backup(_platforms, Log);
        try
        {
            await backup.RunAsync(_b, _x, s, DefaultFolder, _cts.Token);
            _x.BackupScriptId = s.Id;
            _saveSettings();
            LoadCopies();
        }
        catch (OperationCanceledException) { Log("Прервано пользователем."); }
        catch (BackupException ex) { Log("ОШИБКА: " + ex.Message); }
        catch (Exception ex) { Log("ОШИБКА: " + ex.Message); }
        finally
        {
            _cts.Dispose(); _cts = null;
            SetBusy(false);
        }
    }

    async Task RestoreSelected()
    {
        if (_copies.SelectedItems.Count == 0 || _copies.SelectedItems[0].Tag is not BackupFile f) return;
        var what = f.Format switch
        {
            BackupFormat.Dt => "Все данные базы будут ЗАМЕНЕНЫ данными из DT-файла.",
            BackupFormat.Cf => "Конфигурация базы будет ЗАМЕНЕНА конфигурацией из CF-файла и применена к базе.",
            _ => "Файл 1Cv8.1CD будет заменён файлом из архива (текущий будет сохранён рядом с суффиксом .before-restore).",
        };
        if (MessageBox.Show(this, $"Восстановить «{_b.Name}» из\n{f.Path}?\n\n{what}\n\nЗакройте все сеансы этой базы перед восстановлением.",
                "Восстановление", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _tabs.SelectedIndex = 0;
        _cts = new CancellationTokenSource();
        SetBusy(true);
        try { await new Backup(_platforms, Log).RestoreAsync(_b, _x, f, _cts.Token); }
        catch (OperationCanceledException) { Log("Прервано пользователем."); }
        catch (Exception ex) { Log("ОШИБКА: " + ex.Message); }
        finally { _cts.Dispose(); _cts = null; SetBusy(false); }
    }

    void SetBusy(bool busy)
    {
        _cancel.Enabled = busy;
        _script.Enabled = !busy;
        UseWaitCursor = busy;
        if (!busy) ShowInfo(); else _run.Enabled = false;
    }

    void LoadCopies()
    {
        _copies.BeginUpdate();
        _copies.Items.Clear();
        foreach (var f in Backup.ListCopies(_b, _x, _settings.BackupScripts, DefaultFolder))
        {
            var it = new ListViewItem(new[] { Path.GetFileName(f.Path), f.Created.ToString("dd.MM.yyyy HH:mm"), Backup.FormatSize(f.Size), Path.GetDirectoryName(f.Path)! }) { Tag = f };
            _copies.Items.Add(it);
        }
        if (_copies.Items.Count == 0) _copies.Items.Add(new ListViewItem("Копий не найдено") { ForeColor = SystemColors.GrayText });
        _copies.EndUpdate();
    }

    void OpenTargetFolder()
    {
        if (Script is not { } s) return;
        var dir = Backup.ResolveTargets(s, _x, DefaultFolder).FirstOrDefault();
        if (dir != null && Directory.Exists(dir)) Process.Start("explorer.exe", $"\"{dir}\"");
    }
}
