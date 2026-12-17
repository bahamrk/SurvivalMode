using System.Drawing.Drawing2D;

namespace SurvivalMode;

internal static class Ink
{
    public static readonly Color Background = Color.FromArgb(11, 20, 24);
    public static readonly Color Surface = Color.FromArgb(21, 35, 40);
    public static readonly Color Border = Color.FromArgb(47, 66, 73);
    public static readonly Color Muted = Color.FromArgb(164, 187, 193);
    public static readonly Color Paper = Color.FromArgb(239, 249, 249);
    public static readonly Color Accent = Color.FromArgb(97, 238, 188);
    public static readonly Color Low = Color.FromArgb(255, 195, 111);
    public static readonly Color Danger = Color.FromArgb(255, 145, 129);
    public static Font Face(float size, bool bold = false) => new("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
}

internal sealed class Gauge : Control
{
    public int? Value { get; private set; }
    public Gauge()
    {
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Battery";
    }
    public void UpdateValue(int? percent)
    {
        if (Value == percent) return;
        Value = percent;
        AccessibleDescription = percent.HasValue ? $"{percent}%" : "Unknown";
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float stroke = Height * .078f;
        var rect = new RectangleF(stroke, stroke, Width - 2 * stroke, Height - 2 * stroke);
        using var track = new Pen(Ink.Border, stroke);
        using var charge = new Pen(Value <= LastBreath.Threshold ? Ink.Low : Ink.Accent, stroke)
        { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawEllipse(track, rect);
        if (Value is > 0) g.DrawArc(charge, rect, -90, 3.6f * Value.Value);
        using var font = Ink.Face(Value == 100 ? 17 : 19, true);
        TextRenderer.DrawText(g, Value is int p ? $"{p}%" : "—", font, ClientRectangle, Ink.Paper,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
