using System.Diagnostics;
using StartManager.Core;

namespace StartManager.UI;

/// <summary>Saved copies of the base list: create, look inside, restore (replace or add missing), export/import.</summary>
public sealed class ListBackupForm : Form
{
    readonly AppSettings _settings;
    readonly InfoBaseStore _store;
    readonly ListView _copies = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
    };
    readonly ListView _content = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false,
    };
    readonly Label _summary = new() { Dock = DockStyle.Top, Height = 24, Padding = new Padding(2, 4, 0, 0) };
    readonly CheckBox _auto = new() { Text = "Автосохранение списка при каждом изменении, хранить", AutoSize = true, Margin = new Padding(3, 6, 0, 3) };
    readonly NumericUpDown _keep = new() { Minimum = 1, Maximum = 1000, Width = 60 };

    /// <summary>True when ibases.v8i was rewritten — the caller must reload.</summary>
    public bool Changed { get; private set; }

    public ListBackupForm(InfoBaseStore store, AppSettings settings)
    {
        _store = store;
        _settings = settings;
        Text = "Копии списка баз";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(860, 600);
        MinimumSize = new Size(640, 440);
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false;
        MinimizeBox = false;

        _copies.Columns.Add("Дата", 160);
        _copies.Columns.Add("Тип", 90);
        _copies.Columns.Add("Баз", 50, HorizontalAlignment.Right);
        _copies.Columns.Add("Комментарий", 300);
        _copies.SelectedIndexChanged += (_, _) => ShowContent();
        _copies.DoubleClick += (_, _) => Restore(replace: true);

        _content.Columns.Add("База в копии", 260);
        _content.Columns.Add("Папка", 140);
        _content.Columns.Add("Подключение", 360);

        var side = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 200, FlowDirection = FlowDirection.TopDown, Padding = new Padding(8, 0, 0, 0) };
        void Btn(string text, Action a, string? tip = null)
        {
            var b = new Button { Text = text, Width = 188, Height = 30, TextAlign = ContentAlignment.MiddleLeft };
            b.Click += (_, _) => a();
            if (tip != null) new ToolTip().SetToolTip(b, tip);
            side.Controls.Add(b);
        }
        Btn("Сохранить копию сейчас…", SaveNow);
        side.Controls.Add(new Label { Height = 8 });
        Btn("Восстановить список", () => Restore(replace: true), "Список баз станет точно таким, как в копии. Текущий список сначала сохраняется.");
        Btn("Добавить недостающие", () => Restore(replace: false), "Добавить в текущий список базы из копии, которых в нём нет.");
        side.Controls.Add(new Label { Height = 8 });
        Btn("Экспорт в файл…", Export);
        Btn("Импорт из файла…", Import, "Файл .v8i (например, от коллеги) или копия .zip");
        side.Controls.Add(new Label { Height = 8 });
        Btn("Удалить копию", DeleteCopy);
        Btn("Открыть папку копий", () =>
        {
            Directory.CreateDirectory(ListBackup.Dir(_settings));
            Process.Start("explorer.exe", "\"" + ListBackup.Dir(_settings) + "\"");
        });

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_copies);
        split.Panel2.Controls.Add(_content);
        split.Panel2.Controls.Add(_summary);

        var main = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        main.Controls.Add(split);
        main.Controls.Add(side);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, Padding = new Padding(8, 6, 8, 4) };
        _auto.Checked = _settings.ListAutoSave;
        _keep.Value = Math.Clamp(_settings.ListAutoKeep, 1, 1000);
        _auto.CheckedChanged += (_, _) => _settings.ListAutoSave = _auto.Checked;
        _keep.ValueChanged += (_, _) => _settings.ListAutoKeep = (int)_keep.Value;
        bottom.Controls.Add(_auto);
        bottom.Controls.Add(_keep);
        bottom.Controls.Add(new Label { Text = "последних (ручные копии не удаляются)", AutoSize = true, Margin = new Padding(4, 7, 0, 0) });
        bottom.WrapContents = false;
        var close = new Button { Text = "Закрыть", DialogResult = DialogResult.Cancel, Width = 100, Height = 28, Dock = DockStyle.Right };
        var closeBox = new Panel { Dock = DockStyle.Right, Width = 120, Padding = new Padding(0, 6, 8, 6) };
        closeBox.Controls.Add(close);
        CancelButton = close;

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 42 };
        bottom.Dock = DockStyle.Fill;
        footer.Controls.Add(bottom);
        footer.Controls.Add(closeBox);
        Controls.Add(main);
        Controls.Add(footer);
        Load += (_, _) => split.SplitterDistance = (int)(split.Height * 0.5);
        FillCopies();
    }

    ListSnapshot? Selected => _copies.SelectedItems.Count > 0 ? _copies.SelectedItems[0].Tag as ListSnapshot : null;

    void FillCopies(string? select = null)
    {
        _copies.BeginUpdate();
        _copies.Items.Clear();
        foreach (var s in ListBackup.List(_settings))
        {
            var it = new ListViewItem(new[]
            {
                s.Created.ToString("dd.MM.yyyy HH:mm:ss"), s.Auto ? "авто" : "вручную", s.BaseCount.ToString(), s.Comment,
            }) { Tag = s };
            if (!s.Auto) it.Font = new Font(_copies.Font, FontStyle.Bold);
            _copies.Items.Add(it);
            if (select != null && s.Path == select) it.Selected = true;
        }
        _copies.EndUpdate();
        if (_copies.SelectedItems.Count == 0 && _copies.Items.Count > 0) _copies.Items[0].Selected = true;
        if (_copies.Items.Count == 0) { _content.Items.Clear(); _summary.Text = "Копий пока нет."; }
    }

    void ShowContent()
    {
        _content.BeginUpdate();
        _content.Items.Clear();
        if (Selected is { } s)
        {
            try
            {
                var (text, _) = ListBackup.Read(s.Path);
                var current = _store.Bases.Select(b => b.Id).Where(i => i.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                int missing = 0;
                foreach (var sec in IniDocument.Parse(text).Sections.Where(x => x.Name.Length > 0 && !InfoBase.IsGroupSection(x))
                             .OrderBy(x => x.Get("Folder")).ThenBy(x => x.Name))
                {
                    bool absent = !current.Contains(sec.Get("ID") ?? "");
                    if (absent) missing++;
                    var it = new ListViewItem(new[] { sec.Name, sec.Get("Folder") ?? "/", sec.Get("Connect") ?? "" });
                    if (absent) { it.ForeColor = Color.FromArgb(30, 100, 40); it.Font = new Font(_content.Font, FontStyle.Bold); }
                    _content.Items.Add(it);
                }
                _summary.Text = missing > 0
                    ? $"Баз в копии: {_content.Items.Count}. Нет в текущем списке: {missing} (выделены зелёным)."
                    : $"Баз в копии: {_content.Items.Count}. Все они есть в текущем списке.";
            }
            catch (Exception ex) { _summary.Text = "Не удалось прочитать копию: " + ex.Message; }
        }
        _content.EndUpdate();
    }

    void SaveNow()
    {
        var r = Prompt.Show(this, "Сохранить копию списка", ("Комментарий:", ""));
        if (r == null) return;
        try
        {
            var s = ListBackup.Create(_store.UserFile, _settings, auto: false, comment: r[0].Trim());
            FillCopies(s.Path);
        }
        catch (Exception ex) { Error(ex); }
    }

    void Restore(bool replace)
    {
        if (Selected is not { } s) return;
        var msg = replace
            ? $"Заменить текущий список баз копией от {s.Created:dd.MM.yyyy HH:mm}?\n\nБаз в копии: {s.BaseCount}, сейчас в списке: {_store.Bases.Count(b => !b.ReadOnly)}.\nТекущий список будет сохранён как автоматическая копия."
            : $"Добавить в текущий список базы из копии от {s.Created:dd.MM.yyyy HH:mm}, которых в нём нет?";
        if (MessageBox.Show(this, msg, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try
        {
            var (text, extras) = ListBackup.Read(s.Path);
            int n = ListBackup.Restore(text, extras, _store.UserFile, _settings, replace);
            _settings.Save();
            _store.Load();
            Changed = true;
            FillCopies(s.Path);
            MessageBox.Show(this, replace ? $"Список восстановлен, баз: {n}." : $"Добавлено баз: {n}.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { Error(ex); }
    }

    void Export()
    {
        using var d = new SaveFileDialog
        {
            Filter = "Список баз 1С (*.v8i)|*.v8i|Копия StartManager с настройками (*.zip)|*.zip",
            FileName = $"ibases_{DateTime.Now:yyyy-MM-dd}.v8i",
        };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (d.FilterIndex == 2)
            {
                var s = Selected ?? ListBackup.Create(_store.UserFile, _settings, auto: false, comment: "Экспорт");
                File.Copy(s.Path, d.FileName, true);
            }
            else if (Selected is { } s)
            {
                var (text, _) = ListBackup.Read(s.Path);
                File.WriteAllText(d.FileName, text, new System.Text.UTF8Encoding(true));
            }
            else File.Copy(_store.UserFile, d.FileName, true);
            FillCopies(Selected?.Path);
        }
        catch (Exception ex) { Error(ex); }
    }

    void Import()
    {
        using var d = new OpenFileDialog { Filter = "Список баз (*.v8i;*.zip)|*.v8i;*.zip|Все файлы|*.*" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var (text, extras) = ListBackup.ReadAny(d.FileName);
            int count = IniDocument.Parse(text).Sections.Count(x => x.Name.Length > 0 && !InfoBase.IsGroupSection(x));
            var r = MessageBox.Show(this,
                $"В файле баз: {count}.\n\n«Да» — добавить недостающие в текущий список.\n«Нет» — заменить текущий список этим файлом.\n\nТекущий список будет сохранён как копия.",
                "Импорт списка", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;
            int n = ListBackup.Restore(text, extras, _store.UserFile, _settings, replace: r == DialogResult.No);
            _settings.Save();
            _store.Load();
            Changed = true;
            FillCopies();
            MessageBox.Show(this, r == DialogResult.No ? $"Список заменён, баз: {n}." : $"Добавлено баз: {n}.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { Error(ex); }
    }

    void DeleteCopy()
    {
        if (Selected is not { } s) return;
        if (MessageBox.Show(this, $"Удалить копию от {s.Created:dd.MM.yyyy HH:mm}?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        try { File.Delete(s.Path); FillCopies(); }
        catch (Exception ex) { Error(ex); }
    }

    void Error(Exception ex) => MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
}
