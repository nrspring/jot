using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Docnet.Core;
using Docnet.Core.Models;
using Docnet.Core.Readers;
using Jot.Services.Projects.Models;
using SkiaSharp;

namespace Jot.App.Sections.Project;

/// <summary>A picture, or one page of a PDF with the text on it. A picture, or a scanned page, has no text.</summary>
public sealed record MediaPage(Bitmap Image, PageText? Text = null);

/// <summary>
/// Turns a picture or a PDF into bitmaps to draw. Avalonia reads PNG and JPEG itself; a PDF is drawn page by page
/// with PDFium (through Docnet), which Avalonia can't do on its own. PDFium also says where each character of a page is.
/// </summary>
public static class DocumentPreview
{
    /// <summary>PDFium isn't thread-safe and Docnet's library is shared by the whole process, so one render runs at a time.</summary>
    private static readonly SemaphoreSlim PdfLock = new(1, 1);

    /// <summary>
    /// How much bigger than a PDF's natural size (72 dpi) its pages are drawn. The view scales a page down to fit, so
    /// drawing well above its size keeps the text sharp, including on a high-DPI screen.
    /// </summary>
    private const double SharpScale = 3.0;

    /// <summary>A long document drops to this, so thirty pages stay within a sensible amount of memory.</summary>
    private const double CompactScale = 2.0;

    /// <summary>The longest document still drawn at <see cref="SharpScale"/>.</summary>
    private const int MaxSharpPages = 12;

    /// <summary>A page limit, so a very long PDF doesn't fill memory. The file can still be copied out and read elsewhere.</summary>
    public const int MaxPdfPages = 30;

    /// <summary>What to draw for a picture (one) or a PDF (one per page, up to <see cref="MaxPdfPages"/>). Empty for anything else.</summary>
    public static Task<List<MediaPage>> RenderAsync(FileKind kind, byte[] content) => kind switch
    {
        FileKind.Image => Task.Run(() => RenderImage(content)),
        FileKind.Pdf => RenderPdfAsync(content),
        _ => Task.FromResult(new List<MediaPage>())
    };

    private static List<MediaPage> RenderImage(byte[] content)
    {
        if (TryRenderUpright(content) is { } upright)
            return [new MediaPage(upright)];

        using var stream = new MemoryStream(content);
        return [new MediaPage(new Bitmap(stream))];
    }

    /// <summary>
    /// A photo can be stored sideways with a flag saying how to turn it, which is how phones record the way they were held.
    /// Avalonia ignores the flag, so a photo that needs turning is turned here. Null when it doesn't (or can't be read this way).
    /// </summary>
    private static Bitmap? TryRenderUpright(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content);
            using var codec = SKCodec.Create(stream);
            if (codec is null || codec.EncodedOrigin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
                return null;

            using var source = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (source is null)
                return null;

            int w = source.Width, h = source.Height;
            var origin = codec.EncodedOrigin;

            // Where each source point (x, y) goes: x' = a*x + b*y + c, y' = d*x + e*y + f.
            var (a, b, c, d, e, f) = origin switch
            {
                SKEncodedOrigin.TopRight => (-1, 0, w, 0, 1, 0),        // mirrored
                SKEncodedOrigin.BottomRight => (-1, 0, w, 0, -1, h),    // upside down
                SKEncodedOrigin.BottomLeft => (1, 0, 0, 0, -1, h),      // mirrored top to bottom
                SKEncodedOrigin.LeftTop => (0, 1, 0, 1, 0, 0),
                SKEncodedOrigin.RightTop => (0, -1, h, 1, 0, 0),        // a quarter turn clockwise: the usual portrait photo
                SKEncodedOrigin.RightBottom => (0, -1, h, -1, 0, w),
                SKEncodedOrigin.LeftBottom => (0, 1, 0, -1, 0, w),      // a quarter turn the other way
                _ => (1, 0, 0, 0, 1, 0)
            };

            var turnsSides = origin >= SKEncodedOrigin.LeftTop;
            var width = turnsSides ? h : w;
            var height = turnsSides ? w : h;

            using var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(target))
            {
                canvas.Concat(new SKMatrix(a, b, c, d, e, f, 0, 0, 1));
                canvas.DrawBitmap(source, 0, 0);
            }

            var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using var buffer = bitmap.Lock();
            var pixels = target.GetPixels();
            for (var row = 0; row < height; row++)
            {
                var line = new byte[width * 4];
                Marshal.Copy(pixels + row * target.RowBytes, line, 0, line.Length);
                Marshal.Copy(line, 0, buffer.Address + row * buffer.RowBytes, line.Length);
            }

            return bitmap;
        }
        catch (Exception)
        {
            // Whatever goes wrong, the picture is still shown, just not turned.
            return null;
        }
    }

    private static async Task<List<MediaPage>> RenderPdfAsync(byte[] content)
    {
        await PdfLock.WaitAsync();
        try
        {
            // Off the UI thread: drawing even a few pages is slow enough to make the window stutter.
            return await Task.Run(() =>
            {
                // The scale is fixed when the reader is opened, so the page count has to be known first. Opening at 1x
                // just to count is cheap, since nothing is drawn.
                int totalPages;
                using (var probe = DocLib.Instance.GetDocReader(content, new PageDimensions(1.0)))
                    totalPages = probe.GetPageCount();

                var scale = totalPages <= MaxSharpPages ? SharpScale : CompactScale;

                // DocLib.Instance owns the native library for the whole process, so it is not disposed, only the reader.
                using var reader = DocLib.Instance.GetDocReader(content, new PageDimensions(scale));

                var pages = new List<MediaPage>();
                try
                {
                    var count = Math.Min(reader.GetPageCount(), MaxPdfPages);
                    for (var index = 0; index < count; index++)
                    {
                        using var page = reader.GetPageReader(index);
                        // What was typed into a form field is held in an annotation on top of the page, as are stamps,
                        // signatures and added notes, and PDFium leaves all of those out unless asked.
                        var image = ToBitmap(page.GetImage(RenderFlags.RenderAnnotations), page.GetPageWidth(), page.GetPageHeight());
                        pages.Add(new MediaPage(image, ReadText(page)));
                    }

                    return pages;
                }
                catch
                {
                    foreach (var done in pages)
                        done.Image.Dispose();

                    throw;
                }
            });
        }
        finally
        {
            PdfLock.Release();
        }
    }

    /// <summary>The page's text, or null when it has none or it can't be read: the page is still shown.</summary>
    private static PageText? ReadText(IPageReader page)
    {
        try
        {
            var chars = page.GetCharacters()
                .Select(x => new PageChar(x.Char, new Rect(
                    new Point(Math.Min(x.Box.Left, x.Box.Right), Math.Min(x.Box.Top, x.Box.Bottom)),
                    new Point(Math.Max(x.Box.Left, x.Box.Right), Math.Max(x.Box.Top, x.Box.Bottom)))))
                .ToList();

            return chars.Count > 0 ? new PageText(chars) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies PDFium's raw BGRA output into a bitmap, blended onto white first. A page's unpainted background is
    /// transparent, and so are the soft edges of smoothed text: left that way, the dark theme shows through and every
    /// letter comes out heavy.
    /// </summary>
    private static Bitmap ToBitmap(byte[] bgra, int width, int height)
    {
        for (var i = 3; i < bgra.Length; i += 4)
        {
            var alpha = bgra[i];
            if (alpha == 255)
                continue;

            bgra[i - 3] = (byte)((bgra[i - 3] * alpha + 255 * (255 - alpha)) / 255);
            bgra[i - 2] = (byte)((bgra[i - 2] * alpha + 255 * (255 - alpha)) / 255);
            bgra[i - 1] = (byte)((bgra[i - 1] * alpha + 255 * (255 - alpha)) / 255);
            bgra[i] = 255;
        }

        // Drawn at several times its natural size; the view shrinks a page to fit the panel, so it is sharp however wide that is.
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var buffer = bitmap.Lock();

        // A row at a time: the buffer's row length isn't always width * 4.
        var sourceStride = width * 4;
        for (var row = 0; row < height; row++)
            Marshal.Copy(bgra, row * sourceStride, buffer.Address + row * buffer.RowBytes, sourceStride);

        return bitmap;
    }
}
