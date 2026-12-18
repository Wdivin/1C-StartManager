using StartManager.Core;

namespace StartManager.UI;

/// <summary>
/// Platform version box for a base: the list is a tree by level — line (8.5), release (8.5.4),
/// exact build (8.5.4.2072) — and each item says which platform it would launch. Free typing still works.
/// </summary>
public sealed class VersionCombo : ComboBox
{
    sealed record Item(string Value, int Level, string Note, bool Header)
    {
        public override string ToString() => Value;
    }

    public VersionCombo()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        DropDownStyle = ComboBoxStyle.DropDown;
        MaxDropDownItems = 16;
    }

    public void Fill(IReadOnlyList<Platform> platforms)
    {
        Items.Clear();
        string Target(string mask) => PlatformRegistry.Resolve(platforms, mask, Arch.Auto, false)?.Version.ToString() ?? "нет";

        Items.Add(new Item("", 0, "любая: новейшая → " + Target(""), false));
        foreach (var line in platforms.GroupBy(p => p.Line).OrderByDescending(g => g.Max(p => p.Version)))
        {
            bool hasDefault = PlatformRegistry.LineDefaults.TryGetValue(line.Key, out var dv) && !string.IsNullOrWhiteSpace(dv);
            Items.Add(new Item(line.Key, 0, "→ " + Target(line.Key) + (hasDefault ? "  (по умолчанию для линейки)" : ""), true));
            foreach (var rel in line.GroupBy(p => $"{p.Version.Major}.{p.Version.Minor}.{p.Version.Build}").OrderByDescending(g => g.Max(p => p.Version)))
            {
                var builds = rel.GroupBy(p => p.Version).OrderByDescending(g => g.Key).ToList();
                Items.Add(new Item(rel.Key, 1, builds.Count > 1 ? "→ " + Target(rel.Key) : "", false));
                foreach (var b in builds)
                {
                    var arch = string.Join(", ", b.Select(p => p.Arch == Arch.X86 ? "x86" : "x64").Distinct());
                    Items.Add(new Item(b.Key.ToString(), 2, $"({arch}){(b.Any(p => p.Manual) ? "  вручную" : "")}", false));
                }
            }
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var it = (Item)Items[e.Index];
        bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using (var bg = new SolidBrush(sel ? Theme.Selected : BackColor)) e.Graphics.FillRectangle(bg, e.Bounds);
        if ((e.State & DrawItemState.ComboBoxEdit) != 0) { TextRenderer.DrawText(e.Graphics, it.Value, Font, e.Bounds, ForeColor, TextFormatFlags.VerticalCenter); return; }

        const TextFormatFlags f = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        int x = e.Bounds.X + LogicalToDeviceUnits(4) + it.Level * LogicalToDeviceUnits(16);
        var text = it.Value.Length == 0 ? "Не указана" : it.Value;
        using var font = it.Header || it.Value.Length == 0 ? new Font(Font, FontStyle.Bold) : null;
        var ft = font ?? Font;
        TextRenderer.DrawText(e.Graphics, text, ft, new Rectangle(x, e.Bounds.Y, e.Bounds.Right - x, e.Bounds.Height), Theme.Text, f);
        int w = TextRenderer.MeasureText(e.Graphics, text, ft, Size.Empty, f).Width;
        if (it.Note.Length > 0)
            TextRenderer.DrawText(e.Graphics, it.Note, Font, new Rectangle(x + w + LogicalToDeviceUnits(6), e.Bounds.Y, Math.Max(0, e.Bounds.Right - x - w), e.Bounds.Height), Theme.Faint, f);
    }

    protected override void OnDropDown(EventArgs e)
    {
        // Wide enough for the notes
        int w = Width;
        using var g = CreateGraphics();
        foreach (Item it in Items)
            w = Math.Max(w, LogicalToDeviceUnits(30) + it.Level * LogicalToDeviceUnits(16)
                            + TextRenderer.MeasureText(g, (it.Value.Length == 0 ? "Не указана" : it.Value) + "   " + it.Note, Font).Width);
        DropDownWidth = w;
        base.OnDropDown(e);
    }
}
