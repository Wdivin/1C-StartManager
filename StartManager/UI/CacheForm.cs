using StartManager.Core;

namespace StartManager.UI;

/// <summary>Clearing of program (Local) and user (Roaming) 1C caches, including caches of removed bases.</summary>
public sealed class CacheForm : Form
{
    readonly InfoBaseStore _store;
    readonly string? _selectedId;
    readonly ListView _list = new() { Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true };
    readonly CheckBox _allUsers = new() { Text = "Всех пользователей Windows (нужны права администратора)", AutoSize = true };
    readonly Label _summary = new() { Dock = DockStyle.Bottom, Height = 24, ForeColor = SystemColors.GrayText };
    List<CacheCleaner.CacheDir> _dirs = new();

    public CacheForm(InfoBaseStore store, string? selectedBaseId)
    {
        _store = store; _selectedId = selectedBaseId;
        Text = "Очистка кеша 1С";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(960, 600);
        MinimumSize = new Size(760, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        _list.Columns.Add("База", 280);
        _list.Columns.Add("Кеш", 140);
        _list.Columns.Add("Пользователь", 110);
        _list.Columns.Add("Размер", 90, HorizontalAlignment.Right);
        _list.Columns.Add("Каталог", 420);
        _list.ItemChecked += (_, _) => UpdateSummary();

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(6) };
        Button B(string text, Action a) { var b = new Button { Text = text, AutoSize = true }; b.Click += (_, _) => a(); top.Controls.Add(b); return b; }
        B("Выбранная база", () => Mark(d => d.BaseId.Equals(_selectedId ?? "", StringComparison.OrdinalIgnoreCase)));
        B("Удалённые из списка", () => Mark(d => BaseOf(d) == null));
        B("Весь программный", () => Mark(d => !d.IsUserCache));
        B("Весь пользовательский", () => Mark(d => d.IsUserCache));
        B("Всё", () => Mark(_ => true));
        B("Снять отметки", () => Mark(_ => false));

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(6), FlowDirection = FlowDirection.RightToLeft };
        var del = new Button { Text = "Удалить отмеченное", Width = 170 };
        var close = new Button { Text = "Закрыть", Width = 100, DialogResult = DialogResult.Cancel };
        del.Click += (_, _) => DeleteChecked();
        bottom.Controls.AddRange(new Control[] { close, del, _allUsers });
        _allUsers.Margin = new Padding(3, 8, 20, 3);
        _allUsers.CheckedChanged += (_, _) => Reload();
        CancelButton = close;

        var mid = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 8, 0) };
        mid.Controls.Add(_list);
        mid.Controls.Add(_summary);
        Controls.Add(mid);
        Controls.Add(top);
        Controls.Add(bottom);

        Shown += (_, _) => { Reload(); if (_selectedId != null) Mark(d => d.BaseId.Equals(_selectedId, StringComparison.OrdinalIgnoreCase)); };
    }

    InfoBase? BaseOf(CacheCleaner.CacheDir d) =>
        _store.Bases.FirstOrDefault(b => b.Id.Equals(d.BaseId, StringComparison.OrdinalIgnoreCase));

    void Reload()
    {
        UseWaitCursor = true;
        _dirs = CacheCleaner.Find(_allUsers.Checked, withSize: true);
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var d in _dirs.OrderBy(d => BaseOf(d)?.Name ?? "\uffff").ThenBy(d => d.IsUserCache))
        {
            var b = BaseOf(d);
            var it = new ListViewItem(new[]
            {
                b?.Name ?? $"(удалена из списка) {d.BaseId}",
                d.IsUserCache ? "Пользовательский" : "Программный",
                d.Profile,
                Backup.FormatSize(d.Size),
                d.Path,
            }) { Tag = d };
            if (b == null) it.ForeColor = SystemColors.GrayText;
            _list.Items.Add(it);
        }
        _list.EndUpdate();
        UseWaitCursor = false;
        UpdateSummary();
    }

    void Mark(Func<CacheCleaner.CacheDir, bool> pred)
    {
        _list.BeginUpdate();
        foreach (ListViewItem it in _list.Items) it.Checked = pred((CacheCleaner.CacheDir)it.Tag!);
        _list.EndUpdate();
        UpdateSummary();
    }

    void UpdateSummary()
    {
        var chk = _list.CheckedItems.Cast<ListViewItem>().Select(i => (CacheCleaner.CacheDir)i.Tag!).ToList();
        _summary.Text = $"Всего каталогов: {_dirs.Count} ({Backup.FormatSize(_dirs.Sum(d => d.Size))})   Отмечено: {chk.Count} ({Backup.FormatSize(chk.Sum(d => d.Size))})";
    }

    void DeleteChecked()
    {
        var chk = _list.CheckedItems.Cast<ListViewItem>().Select(i => (CacheCleaner.CacheDir)i.Tag!).ToList();
        if (chk.Count == 0) return;
        var running = CacheCleaner.Running1CProcesses();
        var msg = $"Удалить {chk.Count} каталог(ов) кеша ({Backup.FormatSize(chk.Sum(d => d.Size))})?\n\n" +
                  "1С создаст кеш заново при следующем запуске. В пользовательском кеше хранятся локальные настройки клиента — они сбросятся.";
        if (running > 0) msg += $"\n\n⚠ Сейчас запущено процессов 1С: {running}. Кеш открытых баз удалить не получится — лучше закрыть 1С.";
        if (MessageBox.Show(this, msg, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        UseWaitCursor = true;
        var r = CacheCleaner.Delete(chk);
        UseWaitCursor = false;
        var text = $"Удалено: {r.Deleted}, освобождено {Backup.FormatSize(r.Freed)}.";
        if (r.Failed > 0) text += $"\nНе удалось: {r.Failed}\n\n" + string.Join("\n", r.Errors.Take(8));
        MessageBox.Show(this, text, Text, MessageBoxButtons.OK, r.Failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        Reload();
    }

    /// <summary>Quick clear for one base from the context menu (no list window).</summary>
    public static void QuickClear(IWin32Window owner, InfoBase b, bool program, bool user)
    {
        var dirs = CacheCleaner.Find(false, withSize: true)
            .Where(d => d.BaseId.Equals(b.Id, StringComparison.OrdinalIgnoreCase) && (d.IsUserCache ? user : program)).ToList();
        var kind = program && user ? "весь кеш" : program ? "программный кеш" : "пользовательский кеш";
        if (dirs.Count == 0) { MessageBox.Show(owner, $"У базы «{b.Name}» нет кеша ({kind}).", "Очистка кеша"); return; }
        var running = CacheCleaner.Running1CProcesses();
        var msg = $"Очистить {kind} базы «{b.Name}» ({Backup.FormatSize(dirs.Sum(d => d.Size))})?";
        if (running > 0) msg += $"\n\n⚠ Запущено процессов 1С: {running}. Если эта база открыта — сначала закройте её.";
        if (MessageBox.Show(owner, msg, "Очистка кеша", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var r = CacheCleaner.Delete(dirs);
        MessageBox.Show(owner,
            r.Failed == 0 ? $"Готово, освобождено {Backup.FormatSize(r.Freed)}." : $"Не всё удалось удалить (база открыта?):\n{string.Join("\n", r.Errors.Take(5))}",
            "Очистка кеша", MessageBoxButtons.OK, r.Failed == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }
}
