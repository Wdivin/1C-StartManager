namespace StartManager.UI;

/// <summary>Compact rounded search field with a magnifier, hosted in the tool strip.</summary>
public sealed class SearchBox : Control
{
    readonly TextBox _text;

    public SearchBox(TextBox text)
    {
        _text = text;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Color.White;
        _text.BorderStyle = BorderStyle.None;
        _text.BackColor = Color.White;
        Controls.Add(_text);
        _text.GotFocus += (_, _) => Invalidate();
        _text.LostFocus += (_, _) => Invalidate();
        Cursor = Cursors.IBeam;
    }

    int S(int v) => LogicalToDeviceUnits(v);

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int left = S(28);
        _text.SetBounds(left, Math.Max(0, (Height - _text.PreferredHeight) / 2 + 1), Math.Max(10, Width - left - S(8)), _text.PreferredHeight);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _text.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Color.White);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), S(5));
        using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
        using (var p = new Pen(_text.Focused ? Theme.Accent : Color.FromArgb(208, 213, 221))) g.DrawPath(p, path);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        int gs = S(15);
        Theme.DrawGlyph(g, Theme.GSearch, Theme.Faint, new Rectangle(S(8), (Height - gs) / 2, gs, gs));
    }
}
