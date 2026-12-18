using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace StartManager.UI;

public enum RowIcon { None, Folder, FileBase, ServerBase, WebBase, Missing, Star, Clock }

/// <summary>Colours, vector icons and the flat tool strip renderer. Calm palette: white, greys, one muted blue accent.</summary>
public static class Theme
{
    public static readonly Color Text = Color.FromArgb(32, 36, 44);
    public static readonly Color Dim = Color.FromArgb(118, 126, 140);
    public static readonly Color Faint = Color.FromArgb(160, 166, 178);
    public static readonly Color Accent = Color.FromArgb(47, 103, 176);
    public static readonly Color Line = Color.FromArgb(226, 230, 236);
    public static readonly Color Surface = Color.FromArgb(247, 248, 250);
    public static readonly Color Hover = Color.FromArgb(242, 245, 250);
    public static readonly Color Selected = Color.FromArgb(221, 233, 248);
    public static readonly Color SelectedBlur = Color.FromArgb(234, 238, 244);
    public static readonly Color Error = Color.FromArgb(185, 50, 40);
    public static readonly Color Warn = Color.FromArgb(176, 110, 0);
    public static readonly Color Strong = Color.FromArgb(44, 58, 84);   // semibold names (favorites)
    public static readonly Color Green = Color.FromArgb(32, 132, 72);

    static readonly Color FolderBody = Color.FromArgb(232, 178, 72);
    static readonly Color FolderTab = Color.FromArgb(214, 152, 40);
    static readonly Color DbFile = Color.FromArgb(62, 122, 204);
    static readonly Color DbServer = Color.FromArgb(92, 106, 132);
    static readonly Color Web = Color.FromArgb(38, 140, 150);
    static readonly Color StarColor = Color.FromArgb(232, 163, 23);

    /// <summary>Draws a 16x16-ish icon scaled into r.</summary>
    public static void DrawIcon(Graphics g, RowIcon icon, RectangleF r)
    {
        if (icon == RowIcon.None) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 16f, r.Height / 16f);
        switch (icon)
        {
            case RowIcon.Folder:
                using (var b = new SolidBrush(FolderTab)) g.FillPath(b, Rounded(new RectangleF(1, 2.5f, 6.5f, 4), 1.2f));
                using (var b = new SolidBrush(FolderBody)) g.FillPath(b, Rounded(new RectangleF(1, 4, 14, 10), 1.5f));
                using (var p = new Pen(Color.FromArgb(70, 255, 255, 255), 1f)) g.DrawLine(p, 2.5f, 5.5f, 13.5f, 5.5f);
                break;
            case RowIcon.FileBase: Cylinder(g, DbFile); break;
            case RowIcon.Missing:
                Cylinder(g, Color.FromArgb(214, 120, 112));
                using (var b = new SolidBrush(Error)) g.FillEllipse(b, 8.5f, 8.5f, 7.5f, 7.5f);
                using (var p = new Pen(Color.White, 1.4f)) { g.DrawLine(p, 10.4f, 10.4f, 14.1f, 14.1f); g.DrawLine(p, 14.1f, 10.4f, 10.4f, 14.1f); }
                break;
            case RowIcon.ServerBase:
                using (var b = new SolidBrush(DbServer))
                {
                    g.FillPath(b, Rounded(new RectangleF(1.5f, 1.5f, 13, 5.5f), 1.3f));
                    g.FillPath(b, Rounded(new RectangleF(1.5f, 9, 13, 5.5f), 1.3f));
                }
                using (var b = new SolidBrush(Color.FromArgb(110, 214, 140)))
                {
                    g.FillEllipse(b, 3.3f, 3.3f, 2f, 2f);
                    g.FillEllipse(b, 3.3f, 10.8f, 2f, 2f);
                }
                using (var p = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
                {
                    g.DrawLine(p, 7.5f, 4.25f, 12.5f, 4.25f);
                    g.DrawLine(p, 7.5f, 11.75f, 12.5f, 11.75f);
                }
                break;
            case RowIcon.WebBase:
                using (var p = new Pen(Web, 1.3f))
                {
                    g.DrawEllipse(p, 1.5f, 1.5f, 13, 13);
                    g.DrawEllipse(p, 5, 1.5f, 6, 13);
                    g.DrawLine(p, 1.8f, 8, 14.2f, 8);
                    g.DrawLine(p, 3, 4.6f, 13, 4.6f);
                    g.DrawLine(p, 3, 11.4f, 13, 11.4f);
                }
                break;
            case RowIcon.Star:
                using (var b = new SolidBrush(StarColor)) g.FillPolygon(b, StarPoints(8, 8.4f, 7.4f, 3.1f));
                break;
            case RowIcon.Clock:
                using (var p = new Pen(Dim, 1.4f))
                {
                    g.DrawEllipse(p, 1.7f, 1.7f, 12.6f, 12.6f);
                    g.DrawLines(p, new[] { new PointF(8, 4.5f), new PointF(8, 8), new PointF(10.8f, 9.6f) });
                }
                break;
        }
        g.Restore(state);
    }

    /// <summary>Row icon as a bitmap (menus).</summary>
    public static Bitmap IconBitmap(RowIcon icon, int px)
    {
        var bmp = new Bitmap(px, px);
        using var g = Graphics.FromImage(bmp);
        DrawIcon(g, icon, new RectangleF(0, 0, px, px));
        return bmp;
    }

    static void Cylinder(Graphics g, Color c)
    {
        var dark = ControlPaint.Dark(c, 0.1f);
        using var body = new SolidBrush(c);
        using var top = new SolidBrush(ControlPaint.Light(c, 0.55f));
        using var ring = new Pen(Color.FromArgb(120, 255, 255, 255), 1f);
        using var edge = new Pen(dark, 1f);
        g.FillRectangle(body, 2, 3.5f, 12, 9.5f);
        g.FillEllipse(body, 2, 10.5f, 12, 4.5f);
        g.DrawArc(ring, 2.5f, 6.5f, 11, 3.5f, 0, 180);
        g.FillEllipse(top, 2, 1.5f, 12, 4.5f);
        g.DrawEllipse(edge, 2, 1.5f, 12, 4.5f);
    }

    public static PointF[] StarPoints(float cx, float cy, float outer, float inner)
    {
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double a = -Math.PI / 2 + i * Math.PI / 5;
            float rr = i % 2 == 0 ? outer : inner;
            pts[i] = new PointF(cx + (float)(Math.Cos(a) * rr), cy + (float)(Math.Sin(a) * rr));
        }
        return pts;
    }

    public static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>Chevron for expandable rows: right when collapsed, down when expanded.</summary>
    public static void DrawChevron(Graphics g, Rectangle cell, bool expanded, Color c)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = cell.X + cell.Width / 2f, cy = cell.Y + cell.Height / 2f, s = cell.Height / 8f;
        using var p = new Pen(c, Math.Max(1.2f, s * 0.75f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        PointF[] pts = expanded
            ? new[] { new PointF(cx - s * 1.6f, cy - s * 0.8f), new PointF(cx, cy + s * 0.8f), new PointF(cx + s * 1.6f, cy - s * 0.8f) }
            : new[] { new PointF(cx - s * 0.8f, cy - s * 1.6f), new PointF(cx + s * 0.8f, cy), new PointF(cx - s * 0.8f, cy + s * 1.6f) };
        g.DrawLines(p, pts);
        g.Restore(state);
    }

    // ---- Toolbar glyphs from the Windows icon font (Segoe Fluent Icons on 11, MDL2 Assets on 10) ----

    static readonly string? GlyphFont = new InstalledFontCollection().Families
        .Select(f => f.Name).FirstOrDefault(n => n is "Segoe Fluent Icons") ??
        new InstalledFontCollection().Families.Select(f => f.Name).FirstOrDefault(n => n is "Segoe MDL2 Assets");

    public const string GPlay = "\uE768", GWrench = "\uE90F", GAdd = "\uE710", GEdit = "\uE70F", GDelete = "\uE74D",
        GRefresh = "\uE72C", GSave = "\uE74E", GBroom = "\uEA99", GMenu = "\uE700", GDownload = "\uE896", GSearch = "\uE721", GMore = "\uE712";

    /// <summary>Glyph as a bitmap of the given pixel size, or null when no icon font is installed.</summary>
    public static Bitmap? Glyph(string glyph, Color color, int px)
    {
        if (GlyphFont == null) return null;
        var bmp = new Bitmap(px, px);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var f = new Font(GlyphFont, px * 0.72f, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, f, b, new RectangleF(0, 0, px, px + px * 0.04f), sf);
        return bmp;
    }

    public static void DrawGlyph(Graphics g, string glyph, Color color, Rectangle r)
    {
        if (GlyphFont == null) return;
        using var f = new Font(GlyphFont, r.Height * 0.62f, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, glyph, f, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    public sealed class FlatRenderer : ToolStripProfessionalRenderer
    {
        public FlatRenderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBorder(e); return; }
            using var p = new Pen(Line);
            if (e.ToolStrip is StatusStrip) e.Graphics.DrawLine(p, 0, 0, e.ToolStrip.Width, 0);
            else e.Graphics.DrawLine(p, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.Enabled && e.Item.ForeColor == SystemColors.ControlText) e.TextColor = Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            if (e.Vertical)
            {
                using var p = new Pen(Line);
                int x = e.Item.Width / 2;
                e.Graphics.DrawLine(p, x, 6, x, e.Item.Height - 6);
            }
            else base.OnRenderSeparator(e);
        }

        sealed class Colors : ProfessionalColorTable
        {
            static readonly Color HoverBg = Color.FromArgb(232, 239, 249);
            static readonly Color HoverBorder = Color.FromArgb(200, 216, 238);
            static readonly Color PressBg = Color.FromArgb(214, 228, 246);
            public Colors() { UseSystemColors = false; }
            public override Color ToolStripGradientBegin => Color.White;
            public override Color ToolStripGradientMiddle => Color.White;
            public override Color ToolStripGradientEnd => Color.White;
            public override Color ToolStripBorder => Line;
            public override Color StatusStripGradientBegin => Surface;
            public override Color StatusStripGradientEnd => Surface;
            public override Color ButtonSelectedHighlight => HoverBg;
            public override Color ButtonSelectedGradientBegin => HoverBg;
            public override Color ButtonSelectedGradientMiddle => HoverBg;
            public override Color ButtonSelectedGradientEnd => HoverBg;
            public override Color ButtonSelectedBorder => HoverBorder;
            public override Color ButtonPressedGradientBegin => PressBg;
            public override Color ButtonPressedGradientMiddle => PressBg;
            public override Color ButtonPressedGradientEnd => PressBg;
            public override Color ButtonPressedBorder => HoverBorder;
            public override Color ButtonCheckedGradientBegin => PressBg;
            public override Color ButtonCheckedGradientMiddle => PressBg;
            public override Color ButtonCheckedGradientEnd => PressBg;
            public override Color MenuItemSelected => HoverBg;
            public override Color MenuItemSelectedGradientBegin => HoverBg;
            public override Color MenuItemSelectedGradientEnd => HoverBg;
            public override Color MenuItemBorder => HoverBorder;
            public override Color MenuItemPressedGradientBegin => Color.White;
            public override Color MenuItemPressedGradientMiddle => Color.White;
            public override Color MenuItemPressedGradientEnd => Color.White;
            public override Color MenuBorder => Color.FromArgb(205, 210, 218);
            public override Color ToolStripDropDownBackground => Color.White;
            public override Color ImageMarginGradientBegin => Surface;
            public override Color ImageMarginGradientMiddle => Surface;
            public override Color ImageMarginGradientEnd => Surface;
            public override Color SeparatorDark => Line;
            public override Color SeparatorLight => Color.White;
            public override Color CheckBackground => Selected;
            public override Color CheckSelectedBackground => Selected;
            public override Color CheckPressedBackground => Selected;
        }
    }
}
