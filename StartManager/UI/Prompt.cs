namespace StartManager.UI;

/// <summary>Small modal dialog with a few labeled text fields.</summary>
public static class Prompt
{
    public static string[]? Show(IWin32Window owner, string title, params (string Label, string Value)[] fields)
    {
        using var f = new Form
        {
            Text = title, StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.5f),
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10),
        };
        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));
        var boxes = new List<TextBox>();
        foreach (var (label, value) in fields)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 6, 3) });
            var tb = new TextBox { Text = value, Dock = DockStyle.Fill, UseSystemPasswordChar = label.StartsWith("Пароль") };
            boxes.Add(tb);
            t.Controls.Add(tb);
        }
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
        var cancel = new Button { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 90 };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        t.Controls.Add(buttons);
        t.SetColumnSpan(buttons, 2);
        f.Controls.Add(t);
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        // Start in the first empty field (e.g. the password when the user is already filled in)
        f.Shown += (_, _) => (boxes.FirstOrDefault(b => b.TextLength == 0) ?? boxes.FirstOrDefault())?.Focus();
        return f.ShowDialog(owner) == DialogResult.OK ? boxes.Select(b => b.Text).ToArray() : null;
    }
}
