using System.Drawing.Drawing2D;
using System.Runtime.Versioning;

namespace MapleScan.UI;

/// <summary>
/// Hand-drawn glyph icons used where the bundled SVG set doesn't cover the
/// action — currently the toolbar's <em>Add page</em> (green plus) and
/// <em>Remove</em> (red minus). Drawn into a Bitmap so the toolbar can treat
/// them identically to <see cref="IconLoader"/> output.
/// </summary>
[SupportedOSPlatform("windows")]
public static class GlyphIcons
{
    private static readonly Dictionary<string, Bitmap> _cache = new(StringComparer.Ordinal);

    public static Bitmap PageAdd(int size)    => Get($"add|{size}",    size, plus: true,  Color.FromArgb(0x03, 0x9C, 0x23));
    public static Bitmap PageRemove(int size) => Get($"remove|{size}", size, plus: false, Color.FromArgb(0xD1, 0x1C, 0x1C));

    private static Bitmap Get(string key, int size, bool plus, Color color)
    {
        if (_cache.TryGetValue(key, out var cached)) return cached;

        var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // Page outline — top-left of the canvas, leaves room for the badge
            // on the bottom-right. Folded corner makes the shape read as a
            // page rather than a generic rectangle even at 16-20 px.
            var pad = Math.Max(2, size / 12);
            var pageWidth = (int)(size * 0.66);
            var pageHeight = (int)(size * 0.78);
            var pageRect = new Rectangle(pad, pad, pageWidth, pageHeight);
            var fold = Math.Max(3, pageWidth / 4);

            using var pagePath = new GraphicsPath();
            pagePath.AddLines(new[]
            {
                new Point(pageRect.Left, pageRect.Top),
                new Point(pageRect.Right - fold, pageRect.Top),
                new Point(pageRect.Right, pageRect.Top + fold),
                new Point(pageRect.Right, pageRect.Bottom),
                new Point(pageRect.Left, pageRect.Bottom),
            });
            pagePath.CloseFigure();

            using (var fill = new SolidBrush(Color.White))
                g.FillPath(fill, pagePath);
            using (var pen = new Pen(Color.FromArgb(0x72, 0x72, 0x72), Math.Max(1f, size / 18f)))
                g.DrawPath(pen, pagePath);

            // Folded-corner triangle — matches the page outline
            using (var foldPen = new Pen(Color.FromArgb(0x72, 0x72, 0x72), Math.Max(1f, size / 22f)))
                g.DrawLine(foldPen, pageRect.Right - fold, pageRect.Top, pageRect.Right - fold, pageRect.Top + fold);

            // Badge: a coloured circle on the bottom-right with a + or − inside.
            var badgeRadius = (int)(size * 0.32);
            var badgeRect = new Rectangle(
                size - badgeRadius * 2 - 1,
                size - badgeRadius * 2 - 1,
                badgeRadius * 2,
                badgeRadius * 2);
            using (var fill = new SolidBrush(color))
                g.FillEllipse(fill, badgeRect);
            using (var border = new Pen(Color.White, Math.Max(1f, size / 14f)))
                g.DrawEllipse(border, badgeRect);

            using var glyphPen = new Pen(Color.White, Math.Max(1.5f, size / 8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var cx = badgeRect.X + badgeRect.Width / 2f;
            var cy = badgeRect.Y + badgeRect.Height / 2f;
            var arm = badgeRect.Width / 3.6f;
            g.DrawLine(glyphPen, cx - arm, cy, cx + arm, cy);
            if (plus)
                g.DrawLine(glyphPen, cx, cy - arm, cx, cy + arm);
        }

        _cache[key] = bmp;
        return bmp;
    }
}
