using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;

namespace MapleScan.Pdf;

/// <summary>
/// JPEG list → single PDF. Lifted from spc-bridge
/// <c>ScanSessionService.WriteMergedPdfAsync</c> so the layout (one image per
/// page, page sized to the JPEG's pixels at its declared DPI) matches what
/// staff are already used to seeing.
/// </summary>
public static class PdfMerger
{
    public static Task MergeAsync(
        IReadOnlyList<string> jpegPaths,
        string outputPdfPath,
        string title,
        CancellationToken cancellationToken)
    {
        if (jpegPaths.Count == 0)
            throw new InvalidOperationException("Cannot build a PDF with zero pages.");

        return Task.Run(() =>
        {
            using var document = new PdfDocument();
            document.Info.Title = title;

            foreach (var pagePath in jpegPaths)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var image = XImage.FromFile(pagePath);
                var page = document.AddPage();
                page.Width  = XUnit.FromPoint(WidthInPoints(image));
                page.Height = XUnit.FromPoint(HeightInPoints(image));

                using var gfx = XGraphics.FromPdfPage(page);
                gfx.DrawImage(image, 0, 0, page.Width, page.Height);
            }

            if (File.Exists(outputPdfPath))
                File.Delete(outputPdfPath);

            document.Save(outputPdfPath);
        }, cancellationToken);
    }

    private static double WidthInPoints(XImage image)
    {
        var dpi = image.HorizontalResolution > 0 ? image.HorizontalResolution : 96d;
        return image.PixelWidth * 72d / dpi;
    }

    private static double HeightInPoints(XImage image)
    {
        var dpi = image.VerticalResolution > 0 ? image.VerticalResolution : 96d;
        return image.PixelHeight * 72d / dpi;
    }
}
