using System.Runtime.InteropServices;

namespace StartManager.UI;

public enum RowKind { Section, Folder, Base }

/// <summary>What one row shows. Produced by the owner (MainForm) for each node on paint.</summary>
public sealed class RowView
{
    public RowKind Kind;
    public RowIcon Icon;
    public string Text = "";
    public string? Badge;              // grey count after a section/folder name
    public Color? Fore;
    public bool Italic, Bold;
    public string Platform = "", PlatformNote = "";
    public string Date = "";
    public bool DateRecent;
    public string Size = "";
}

/// <summary>
/// Tree of bases with columns (name / platform / last launch / size), drawn by hand:
/// soft selection, hover, chevrons instead of +/- boxes, vector icons.
/// </summary>
public sealed class BaseTree : TreeView
{
    public Func<TreeNode, RowView?>? Describe;
    public event Action? ColumnsChanged;
    TreeNode? _hover;
    int _lastWidth = -1;

    public BaseTree()
    {
        DrawMode = TreeViewDrawMode.OwnerDrawAll;
        FullRowSelect = true;
        ShowLines = false;
        ShowRootLines = true;
        HideSelection = false;
        BorderStyle = BorderStyle.None;
        ForeColor = Theme.Text;
    }

    public int S(int v) => LogicalToDeviceUnits(v);

    static readonly FontFamily? SemiboldFamily =
        System.Drawing.FontFamily.Families.FirstOrDefault(f => f.Name == "Segoe UI Semibold");

    /// <summary>Column rectangles (x, width) for a given client width: name, platform, date, size.</summary>
    public (int nameRight, Rectangle platform, Rectangle date, Rectangle size) Columns(int width, int y = 0, int h = 0)
    {
        int pad = S(12);
        var size = new Rectangle(width - pad - S(70), y, S(70), h);
        var date = new Rectangle(size.X - S(96), y, S(84), h);
        var plat = new Rectangle(date.X - S(112), y, S(104), h);
        return (plat.X - S(10), plat, date, size);
    }

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SendMessage(Handle, 0x112C /*TVM_SETEXTENDEDSTYLE*/, (IntPtr)0x0004, (IntPtr)0x0004); // TVS_EX_DOUBLEBUFFER
        ItemHeight = S(26);
        Indent = S(18);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = S(26);
        Indent = S(18);
    }

    Rectangle RowRect(TreeNode n) => new(0, n.Bounds.Y, ClientSize.Width, n.Bounds.Height);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var n = GetNodeAt(0, e.Y);
        if (n == _hover) return;
        if (_hover != null && _hover.TreeView == this) Invalidate(RowRect(_hover));
        _hover = n;
        if (n != null) Invalidate(RowRect(n));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != null && _hover.TreeView == this) Invalidate(RowRect(_hover));
        _hover = null;
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Invalidate(); }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void WndProc(ref Message m)
    {
        // Left click on a chevron, or anywhere on a section row, toggles it (sections are never selected).
        if (m.Msg is 0x0201 or 0x0203) // WM_LBUTTONDOWN, WM_LBUTTONDBLCLK
        {
            int lp = (int)(long)m.LParam;
            int mx = (short)(lp & 0xFFFF), my = (short)((lp >> 16) & 0xFFFF);
            var n = GetNodeAt(0, my);
            if (n != null)
            {
                bool section = Describe?.Invoke(n)?.Kind == RowKind.Section;
                bool onChevron = n.Nodes.Count > 0 && mx < (n.Level + 1) * Indent + S(2);
                if (section || onChevron)
                {
                    if (!Focused) Focus();
                    if (n.Nodes.Count > 0 && (m.Msg == 0x0201 || !section)) { if (n.IsExpanded) n.Collapse(); else n.Expand(); }
                    return;
                }
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnDrawNode(DrawTreeNodeEventArgs e)
    {
        var n = e.Node;
        if (n == null || e.Bounds.Height <= 0 || e.Bounds.Width <= 0) return;
        if (ClientSize.Width != _lastWidth) { _lastWidth = ClientSize.Width; ColumnsChanged?.Invoke(); }

        var g = e.Graphics;
        var row = new Rectangle(0, e.Bounds.Y, ClientSize.Width, e.Bounds.Height);
        var v = Describe?.Invoke(n) ?? new RowView { Text = n.Text };
        bool selected = n == SelectedNode && v.Kind != RowKind.Section;

        var bg = selected ? (Focused ? Theme.Selected : Theme.SelectedBlur) : n == _hover && v.Kind != RowKind.Section ? Theme.Hover : BackColor;
        using (var b = new SolidBrush(bg)) g.FillRectangle(b, row);
        if (selected && Focused)
            using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, row.Y + S(4), S(3), row.Height - S(8));

        int x = n.Level * Indent;
        if (n.Nodes.Count > 0)
            Theme.DrawChevron(g, new Rectangle(x + S(2), row.Y, Indent - S(2), row.Height), n.IsExpanded, v.Kind == RowKind.Section ? Theme.Accent : Theme.Dim);
        x += Indent + S(2);

        var cols = Columns(ClientSize.Width, row.Y, row.Height);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        if (v.Kind == RowKind.Section)
        {
            using var f = new Font(Font.FontFamily, Font.Size * 0.86f, FontStyle.Bold);
            if (v.Icon != RowIcon.None)
            {
                int isz = S(14);
                Theme.DrawIcon(g, v.Icon, new RectangleF(x, row.Y + (row.Height - isz) / 2f, isz, isz));
                x += isz + S(7);
            }
            var text = v.Text.ToUpperInvariant();
            var sz = TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, text, f, new Rectangle(x, row.Y, cols.nameRight - x, row.Height), Theme.Accent, flags | TextFormatFlags.NoPadding);
            int after = x + sz.Width + S(8);
            if (v.Badge != null)
            {
                TextRenderer.DrawText(g, v.Badge, f, new Rectangle(after, row.Y, S(60), row.Height), Theme.Faint, flags | TextFormatFlags.NoPadding);
                after += TextRenderer.MeasureText(g, v.Badge, f, Size.Empty, TextFormatFlags.NoPadding).Width + S(8);
            }
            using var p = new Pen(Theme.Line);
            int ly = row.Y + row.Height / 2;
            if (after < row.Right - S(12)) g.DrawLine(p, after, ly, row.Right - S(12), ly);
            return;
        }

        int iconSize = S(16);
        Theme.DrawIcon(g, v.Icon, new RectangleF(x, row.Y + (row.Height - iconSize) / 2f, iconSize, iconSize));
        x += iconSize + S(8);

        // Bold = Segoe UI Semibold in a soft slate colour, not heavy black
        var italic = v.Italic ? FontStyle.Italic : FontStyle.Regular;
        using (var f = v.Bold ? new Font(SemiboldFamily ?? Font.FontFamily, Font.Size, italic | (SemiboldFamily == null ? FontStyle.Bold : 0))
                     : v.Italic ? new Font(Font, italic) : null)
        {
            var font = f ?? Font;
            int textRight = v.Kind == RowKind.Folder ? row.Right - S(12) : cols.nameRight;
            TextRenderer.DrawText(g, v.Text, font, new Rectangle(x, row.Y, Math.Max(0, textRight - x), row.Height), v.Fore ?? (v.Bold ? Theme.Strong : Theme.Text), flags);
            if (v.Badge != null)
            {
                int w = TextRenderer.MeasureText(g, v.Text, font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                TextRenderer.DrawText(g, v.Badge, Font, new Rectangle(x + w, row.Y, S(60), row.Height), Theme.Faint, flags);
            }
        }
        if (v.Kind != RowKind.Base) return;

        var fore = v.Fore ?? Theme.Text;
        int pw = v.Platform.Length == 0 ? 0 : TextRenderer.MeasureText(g, v.Platform, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        TextRenderer.DrawText(g, v.Platform, Font, cols.platform, fore, flags);
        if (v.PlatformNote.Length > 0)
            TextRenderer.DrawText(g, v.PlatformNote, Font, new Rectangle(cols.platform.X + pw, row.Y, Math.Max(0, cols.platform.Width - pw), row.Height), Theme.Faint, flags);
        TextRenderer.DrawText(g, v.Date, Font, cols.date, v.DateRecent ? Theme.Accent : Theme.Dim, flags);
        TextRenderer.DrawText(g, v.Size, Font, cols.size, Theme.Dim, flags | TextFormatFlags.Right);
    }
}

/// <summary>Column titles above a <see cref="BaseTree"/>, aligned with its columns.</summary>
public sealed class BaseTreeHeader : Control
{
    readonly BaseTree _tree;

    public BaseTreeHeader(BaseTree tree)
    {
        _tree = tree;
        DoubleBuffered = true;
        Dock = DockStyle.Top;
        BackColor = Color.White;
        tree.ColumnsChanged += Invalidate;
        tree.SizeChanged += (_, _) => Invalidate();
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Height = LogicalToDeviceUnits(28); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Height = LogicalToDeviceUnits(28); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int w = _tree.ClientSize.Width;
        var cols = _tree.Columns(w, 0, Height);
        using var f = new Font(Font.FontFamily, Font.Size * 0.9f);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, "Наименование", f, new Rectangle(_tree.S(10), 0, cols.nameRight, Height), Theme.Dim, flags);
        TextRenderer.DrawText(g, "Платформа", f, cols.platform, Theme.Dim, flags);
        TextRenderer.DrawText(g, "Запуск", f, cols.date, Theme.Dim, flags);
        TextRenderer.DrawText(g, "Размер", f, cols.size, Theme.Dim, flags | TextFormatFlags.Right);
        using var p = new Pen(Theme.Line);
        g.DrawLine(p, 0, Height - 1, Width, Height - 1);
    }
}
