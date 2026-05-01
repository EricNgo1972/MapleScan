using System.Reflection;
using System.Runtime.Versioning;

namespace MapleScan.UI;

/// <summary>
/// Renders the SVG icons embedded in <c>MapleScan/Images</c> into
/// <see cref="Bitmap"/> instances at a requested pixel size. Results are cached
/// per (name, size, rotation) — toolbar buttons reuse the same Bitmap on every
/// repaint, and rendering happens once per icon per session.
/// </summary>
[SupportedOSPlatform("windows")]
public static class IconLoader
{
    private static readonly Dictionary<string, Bitmap> _cache = new(StringComparer.Ordinal);

    /// <summary>
    /// Render <c>Images/{name}.svg</c> at <paramref name="size"/>×<paramref name="size"/>.
    /// <paramref name="rotation"/> is one of <see cref="RotateFlipType"/> — handy for
    /// reusing a single chevron asset as both up- and down-arrows without keeping
    /// two near-identical SVG files.
    /// </summary>
    public static Bitmap Load(string name, int size, RotateFlipType rotation = RotateFlipType.RotateNoneFlipNone)
    {
        var key = $"{name}|{size}|{(int)rotation}";
        if (_cache.TryGetValue(key, out var cached)) return cached;

        var asm = typeof(IconLoader).Assembly;
        var resourceName = ResolveResourceName(asm, name)
            ?? throw new FileNotFoundException($"Embedded SVG '{name}' not found.");

        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException($"Resource stream for '{resourceName}' could not be opened.");

        var doc = Svg.SvgDocument.Open<Svg.SvgDocument>(stream);
        var bmp = doc.Draw(size, size);
        if (rotation != RotateFlipType.RotateNoneFlipNone)
            bmp.RotateFlip(rotation);

        _cache[key] = bmp;
        return bmp;
    }

    /// <summary>
    /// Resolve the maple icon. The .ico is embedded into the executable via
    /// <c>&lt;ApplicationIcon&gt;</c> in the .csproj, so we extract it from the
    /// running EXE — works whether or not the loose <c>Images/maple.ico</c>
    /// file was copied to the output directory.
    /// </summary>
    public static Icon LoadAppIcon()
    {
        if (_appIcon is not null) return _appIcon;

        // Path 1: extract the icon resource Windows embedded into the exe.
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                var icon = Icon.ExtractAssociatedIcon(exe);
                if (icon is not null) return _appIcon = icon;
            }
        }
        catch { /* fall through */ }

        // Path 2: loose .ico next to the exe (dev convenience).
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Images", "maple.ico");
            if (File.Exists(path))
                return _appIcon = new Icon(path);
        }
        catch { /* fall through */ }

        return _appIcon = SystemIcons.Application;
    }

    private static Icon? _appIcon;

    private static string? ResolveResourceName(Assembly asm, string name)
    {
        var suffix = $".Images.{name}.svg";
        return asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }
}
