using StartManager.Core;

namespace StartManager.UI;

/// <summary>"Сведения по информационной базе": every field selectable/copyable, plus "copy all".</summary>
public sealed class BaseInfoForm : Form
{
    readonly List<(string Label, string Value)> _rows = new();

    public BaseInfoForm(InfoBase b, BaseExtras x, IReadOnlyList<Platform> platforms)
    {
        Text = "Сведения по информационной базе";
        Font = new Font("Segoe UI", 9.75f);
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font;
        Padding = new Padding(20, 16, 20, 14);

        string run;
        try
        {
            var plan = Launcher.Build(b, x, LaunchMode.Enterprise, platforms);
            run = $"{plan.Platform}  →  {plan.Exe}";
        }
        catch (LaunchException ex) { run = ex.Message.Replace("\n", " "); }

        _rows.Add(("Наименование", b.Name));
        _rows.Add(("Идентификатор", b.Id));
        _rows.Add(("Размещение", b.Connect));
        _rows.Add(("Тип", b.KindText));
        _rows.Add(("Папка в списке", InfoBaseStore.NormalizeFolder(b.Folder)));
        _rows.Add(("Платформа", string.IsNullOrEmpty(b.Version) ? "не указана (новейшая)" : b.Version));
        _rows.Add(("Будет запущено", run));
        if (x.LastLaunch is { } d) _rows.Add(("Последний запуск", d.ToString("dd.MM.yyyy HH:mm")));
        _rows.Add(("Список баз", b.SourceFile));
        _rows.Add(("Тип списка баз", b.ReadOnly ? "Общий (только чтение)" : "Локальный"));

        var title = new Label { Text = Text, AutoSize = true, ForeColor = Theme.Accent, Font = new Font(Font.FontFamily, 12f, FontStyle.Bold), Padding = new Padding(0, 0, 0, 12) };
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 520));
        foreach (var (label, value) in _rows)
        {
            grid.Controls.Add(new Label { Text = label + ":", AutoSize = true, ForeColor = Theme.Dim, Anchor = AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 6, 12, 6) });
            var mono = label == "Идентификатор";
            grid.Controls.Add(new TextBox
            {
                Text = value, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Theme.Text,
                Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 6), TabStop = true,
                Font = mono ? new Font("Consolas", 10f) : Font,
            });
        }

        var copy = new Button { Text = "Копировать всё", AutoSize = true, MinimumSize = new Size(140, 0) };
        copy.Click += (_, _) =>
        {
            Clipboard.SetText(string.Join(Environment.NewLine, _rows.Select(r => $"{r.Label}: {r.Value}")));
            copy.Text = "Скопировано ✓";
        };
        var close = new Button { Text = "Закрыть", AutoSize = true, MinimumSize = new Size(110, 0), DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { Anchor = AnchorStyles.Right, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(0, 14, 0, 0) };
        buttons.Controls.Add(close);
        buttons.Controls.Add(copy);
        CancelButton = close;

        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Location = new Point(Padding.Left, Padding.Top) };
        root.Controls.Add(title);
        root.Controls.Add(grid);
        root.Controls.Add(buttons);
        Controls.Add(root);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Shown += (_, _) => close.Focus();
    }
}
