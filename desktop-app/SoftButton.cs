using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace HccLongPhu;

// Native Button semantics/keyboard/accessibility with a custom WinForms paint surface.
internal sealed class SoftButton : Button
{
    public static readonly Color Accent = Color.FromArgb(155, 30, 43);
    private bool hovered;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int NavigationIcon { get; init; } = -1;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected { get; set; }
    public float RenderedFontSize { get; private set; }
    public int RenderedTextWidth { get; private set; }
    public int AvailableTextWidth { get; private set; }
    public int RenderedTextHeight { get; private set; }
    public int AvailableTextHeight { get; private set; }

    public SoftButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Width <= 3 || Height <= 3) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Color.White);
        var scale = DeviceDpi / 96f;
        var bounds = new RectangleF(1, 1, Width - 3, Height - 3);
        var navigation = NavigationIcon >= 0;
        var fill = Selected ? Accent : hovered ? Color.FromArgb(251, 233, 237) : Color.White;
        var ink = !Enabled ? Color.FromArgb(145, 149, 159) : Selected ? Color.White : Color.FromArgb(49, 54, 66);
        using var shape = RoundedShape(bounds, (navigation ? 15 : 9) * scale);
        using var brush = new SolidBrush(fill);
        using var border = new Pen(Selected ? Accent : hovered ? Color.FromArgb(232, 163, 174) : Color.FromArgb(225, 229, 236));
        g.FillPath(brush, shape);
        g.DrawPath(border, shape);

        var vertical = navigation && Width < 245 * scale;
        var iconSize = 24 * scale;
        var gap = 12 * scale;
        var textTop = vertical ? (int)(35 * scale) : 0;
        AvailableTextWidth = Math.Max(1, (int)(Width - (vertical || !navigation ? 20 : 76) * scale));
        AvailableTextHeight = Math.Max(1, Height - textTop - (vertical ? (int)(4 * scale) : 0));
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix
            | (vertical ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        var measureBounds = vertical ? new Size(AvailableTextWidth, int.MaxValue) : Size.Empty;
        var fontSize = navigation ? 11.5f : 10f;
        Font drawFont;
        Size measured;
        while (true)
        {
            drawFont = new Font("Segoe UI", fontSize, navigation ? FontStyle.Bold : FontStyle.Regular);
            measured = TextRenderer.MeasureText(g, Text, drawFont, measureBounds, flags);
            if (fontSize <= 8.5f || (measured.Width <= AvailableTextWidth && measured.Height <= AvailableTextHeight
                && (!vertical || measured.Height <= 2 * TextRenderer.MeasureText(g, "Ág", drawFont, Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height))) break;
            drawFont.Dispose();
            fontSize -= 0.25f;
        }
        using (drawFont)
        {
            RenderedFontSize = fontSize;
            RenderedTextWidth = measured.Width;
            RenderedTextHeight = measured.Height;
            Rectangle textBounds;
            if (!navigation) textBounds = ClientRectangle;
            else if (vertical)
            {
                DrawIcon(g, NavigationIcon, new RectangleF((Width - iconSize) / 2, 7 * scale, iconSize, iconSize), ink, scale);
                textBounds = new Rectangle((Width - AvailableTextWidth) / 2, textTop, AvailableTextWidth, AvailableTextHeight);
            }
            else
            {
                var start = (Width - measured.Width - iconSize - gap) / 2;
                DrawIcon(g, NavigationIcon, new RectangleF(start, (Height - iconSize) / 2, iconSize, iconSize), ink, scale);
                textBounds = new Rectangle((int)(start + iconSize + gap), 0, measured.Width + 2, Height);
            }
            TextRenderer.DrawText(g, Text, drawFont, textBounds, ink,
                flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(Selected ? Color.White : Accent) { DashStyle = DashStyle.Dot };
            using var focusShape = RoundedShape(new RectangleF(5, 5, Width - 11, Height - 11), 11 * scale);
            g.DrawPath(focus, focusShape);
        }
    }

    internal static GraphicsPath RoundedShape(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0) return path;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void DrawIcon(Graphics graphics, int kind, RectangleF bounds, Color color, float scale)
    {
        var previous = graphics.Save();
        graphics.TranslateTransform(bounds.X, bounds.Y);
        graphics.ScaleTransform(bounds.Width / 24, bounds.Height / 24);
        using var pen = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (kind)
        {
            case 0:
                graphics.DrawRectangle(pen, 4, 3, 16, 18);
                graphics.DrawLine(pen, 8, 3, 8, 21);
                graphics.DrawLines(pen, [new PointF(13, 3), new(13, 11), new(16, 9), new(19, 11), new(19, 3)]);
                break;
            case 1:
                graphics.DrawLines(pen, [new PointF(3, 8), new(12, 3), new(21, 8), new(3, 8)]);
                graphics.DrawLine(pen, 3, 21, 21, 21);
                for (var x = 6; x <= 18; x += 6) graphics.DrawLine(pen, x, 11, x, 18);
                break;
            case 2:
                using (var bubble = RoundedShape(new RectangleF(3, 3, 18, 14), 4)) graphics.DrawPath(pen, bubble);
                graphics.DrawLines(pen, [new PointF(7, 17), new(5, 21), new(12, 17)]);
                for (var x = 8; x <= 16; x += 4) graphics.DrawEllipse(pen, x, 9, 0.6f, 0.6f);
                break;
            case 3:
                graphics.DrawLines(pen, [new PointF(12, 21), new(4, 21), new(4, 3), new(14, 3), new(19, 8), new(19, 10)]);
                graphics.DrawLines(pen, [new PointF(14, 3), new(14, 8), new(19, 8)]);
                graphics.DrawEllipse(pen, 12, 12, 7, 7);
                graphics.DrawLine(pen, 18, 18, 22, 22);
                break;
            case 4:
                graphics.DrawRectangle(pen, 3, 3, 6, 6);
                graphics.DrawRectangle(pen, 15, 3, 6, 6);
                graphics.DrawRectangle(pen, 3, 15, 6, 6);
                graphics.DrawLines(pen, [new PointF(15, 15), new(15, 20), new(20, 20), new(20, 15), new(18, 15)]);
                break;
            case 5:
                using (var screen = RoundedShape(new RectangleF(2, 4, 20, 16), 3)) graphics.DrawPath(pen, screen);
                graphics.DrawPolygon(pen, [new PointF(10, 8), new(16, 12), new(10, 16)]);
                break;
        }
        graphics.Restore(previous);
    }
}
