namespace StartManager.UI;

/// <summary>Card under the list: icon + name + kind tag, then "label  value" lines.</summary>
public sealed class DetailsView : Control
{
    public sealed record Line(string Label, string Value, Color? Color = null);

    RowIcon _icon;
    string _title = "", _tag = "";
    List<Line> _lines = new();
    readonly ToolTip _tip = new();

    public DetailsView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Surface;
        SetStyle(ControlStyles.Selectable, false);
    }

    public void Display(RowIcon icon, string title, string tag, List<Line> lines)
    {
        (_icon, _title, _tag, _lines) = (icon, title, tag, lines);
        _tip.SetToolTip(this, string.Join(Environment.NewLine, lines.Select(l => $"{l.Label}: {l.Value}")));
        Invalidate();
    }

    public void Clear(string hint = "")
    {
        (_icon, _title, _tag, _lines) = (RowIcon.None, hint, "", new());
        _tip.SetToolTip(this, null);
        Invalidate();
    }

    int S(int v) => LogicalToDeviceUnits(v);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var p = new Pen(Theme.Line)) g.DrawLine(p, 0, 0, Width, 0);
        const TextFormatFlags one = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        int x = S(16), y = S(12);

        if (_icon == RowIcon.None && _lines.Count == 0)
        {
            TextRenderer.DrawText(g, _title, Font, new Rectangle(x, y, Width - 2 * x, S(24)), Theme.Faint, one);
            return;
        }

        int isz = S(20);
        Theme.DrawIcon(g, _icon, new RectangleF(x, y + S(2), isz, isz));
        using var titleFont = new Font(Font.FontFamily, Font.Size * 1.2f, FontStyle.Bold);
        int tx = x + isz + S(10);
        var tagSize = _tag.Length > 0 ? TextRenderer.MeasureText(g, _tag, Font) : Size.Empty;
        int titleMax = Width - tx - S(16) - (tagSize.Width + S(16));
        int tw = Math.Min(TextRenderer.MeasureText(g, _title, titleFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + S(4), Math.Max(0, titleMax));
        TextRenderer.DrawText(g, _title, titleFont, new Rectangle(tx, y, tw, S(24)), Theme.Text, one);
        if (_tag.Length > 0)
        {
            var pill = new Rectangle(tx + tw + S(10), y + S(3), tagSize.Width + S(4), S(19));
            using (var path = Theme.Rounded(pill, S(9) / 1f))
            using (var b = new SolidBrush(Color.FromArgb(228, 233, 240)))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillPath(b, path);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
            }
            TextRenderer.DrawText(g, _tag, Font, pill, Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        y += S(34);
        int labelW = _lines.Count == 0 ? 0 : _lines.Max(l => TextRenderer.MeasureText(g, l.Label, Font).Width) + S(12);
        int lineH = S(22);
        foreach (var l in _lines)
        {
            if (y + lineH > Height) break;
            TextRenderer.DrawText(g, l.Label, Font, new Rectangle(x, y, labelW, lineH), Theme.Dim, one);
            TextRenderer.DrawText(g, l.Value, Font, new Rectangle(x + labelW, y, Width - x - labelW - S(16), lineH), l.Color ?? Theme.Text, one);
            y += lineH;
        }
    }
}
