#:package SkiaSharp@3.119.4

// Draws Jot's icon and writes it as a multi-size .ico. This file is the icon's source: change it, then run
// from the repository root:
//
//     dotnet run tools/icon/make-icon.cs
//
// An optional argument names a PNG to write with every size laid out on dark and light, to check the result.
//
// The icon is an amber note page with a folded corner and a Markdown "#" on it. From 32 px up it sits on a dark
// tile; below that the tile is dropped so the page can use the whole canvas and the "#" stays readable.

using SkiaSharp;

const string IconPath = "Jot.App/Assets/jot.ico";
int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

if (!Directory.Exists(Path.GetDirectoryName(IconPath)))
{
    Console.Error.WriteLine("Run this from the repository root.");
    return 1;
}

var images = sizes.Select(Draw).ToList();
WriteIcon(IconPath, images);
Console.WriteLine($"Wrote {IconPath}");

if (args.Length > 0)
{
    WritePreview(args[0], images);
    Console.WriteLine($"Wrote {args[0]}");
}

return 0;

static SKBitmap Draw(int size)
{
    var bitmap = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(SKColors.Transparent);

    // The small sizes are laid out by hand, pixel by pixel; the rest scale one 256 px drawing.
    var shape = size switch
    {
        16 => new Shape(new(2, 0, 14, 16), 1, 4, new(4, 5, 12, 13), 6, 9, 7, 10, 1),
        20 => new Shape(new(2, 0, 18, 20), 1.5f, 5, new(5, 6, 15, 16), 7, 11, 8, 12, 2),
        24 => new Shape(new(3, 0, 21, 24), 2, 6, new(6, 8, 18, 20), 9, 13, 11, 15, 2),
        _ => Scaled(size / 256f),
    };

    if (size >= 32)
    {
        DrawTile(canvas, size);
    }

    DrawPage(canvas, shape);
    DrawHash(canvas, shape);
    return bitmap;
}

// The 256 px drawing at another size, with every straight edge moved onto a whole pixel.
static Shape Scaled(float scale)
{
    float At(float value) => MathF.Round(value * scale);

    var stroke = MathF.Max(2, At(18));
    return new Shape(
        new(At(60), At(36), At(196), At(220)), 14 * scale, At(44),
        new(At(80), At(94), At(176), At(190)),
        At(101), At(137), At(115), At(151), stroke);
}

static void DrawTile(SKCanvas canvas, int size)
{
    var inset = MathF.Round(size * 8 / 256f);
    var tile = new SKRect(inset, inset, size - inset, size - inset);
    var radius = size * 54 / 256f;

    using var fill = new SKPaint { IsAntialias = true };
    fill.Shader = SKShader.CreateLinearGradient(
        new(0, tile.Top), new(0, tile.Bottom),
        [SKColor.Parse("#26272D"), SKColor.Parse("#0E0F11")], SKShaderTileMode.Clamp);
    canvas.DrawRoundRect(tile, radius, radius, fill);

    // A lighter edge, so the tile doesn't vanish into a dark taskbar.
    var width = MathF.Max(1, size * 3 / 256f);
    using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width };
    edge.Color = SKColor.Parse("#4A4B53");
    tile.Inflate(-width / 2, -width / 2);
    canvas.DrawRoundRect(tile, radius - width / 2, radius - width / 2, edge);
}

static void DrawPage(SKCanvas canvas, Shape shape)
{
    var (page, radius, fold) = (shape.Page, shape.Radius, shape.Fold);
    var corner = radius * 2;

    using var outline = new SKPath();
    outline.MoveTo(page.Left + radius, page.Top);
    outline.LineTo(page.Right - fold, page.Top);
    outline.LineTo(page.Right, page.Top + fold);
    outline.LineTo(page.Right, page.Bottom - radius);
    outline.ArcTo(new(page.Right - corner, page.Bottom - corner, page.Right, page.Bottom), 0, 90, false);
    outline.LineTo(page.Left + radius, page.Bottom);
    outline.ArcTo(new(page.Left, page.Bottom - corner, page.Left + corner, page.Bottom), 90, 90, false);
    outline.LineTo(page.Left, page.Top + radius);
    outline.ArcTo(new(page.Left, page.Top, page.Left + corner, page.Top + corner), 180, 90, false);
    outline.Close();

    using var fill = new SKPaint { IsAntialias = true };
    fill.Shader = SKShader.CreateLinearGradient(
        new(0, page.Top), new(0, page.Bottom),
        [SKColor.Parse("#F7C565"), SKColor.Parse("#F2B544"), SKColor.Parse("#E5A537")], SKShaderTileMode.Clamp);
    canvas.DrawPath(outline, fill);

    using var flap = new SKPath();
    flap.MoveTo(page.Right - fold, page.Top);
    flap.LineTo(page.Right - fold, page.Top + fold);
    flap.LineTo(page.Right, page.Top + fold);
    flap.Close();

    using var shade = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#A9741C") };
    canvas.DrawPath(flap, shade);
}

static void DrawHash(SKCanvas canvas, Shape shape)
{
    var (hash, stroke) = (shape.Hash, shape.Stroke);
    using var ink = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#1A1306") };

    foreach (var x in new[] { shape.FirstColumn, shape.SecondColumn })
    {
        canvas.DrawRect(new SKRect(x, hash.Top, x + stroke, hash.Bottom), ink);
    }

    foreach (var y in new[] { shape.FirstRow, shape.SecondRow })
    {
        canvas.DrawRect(new SKRect(hash.Left, y, hash.Right, y + stroke), ink);
    }
}

// An .ico is a directory of images. The 256 px one is stored as PNG and the others as 32-bit bitmaps, which is
// what Windows itself does and what every tool that reads icons understands.
static void WriteIcon(string path, List<SKBitmap> images)
{
    var blocks = images.Select(image => image.Width >= 256 ? Png(image) : Dib(image)).ToList();

    using var writer = new BinaryWriter(File.Create(path));
    writer.Write((short)0);
    writer.Write((short)1);
    writer.Write((short)images.Count);

    var offset = 6 + 16 * images.Count;
    for (var i = 0; i < images.Count; i++)
    {
        var side = (byte)(images[i].Width % 256); // 0 means 256
        writer.Write(side);
        writer.Write(side);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write(blocks[i].Length);
        writer.Write(offset);
        offset += blocks[i].Length;
    }

    foreach (var block in blocks)
    {
        writer.Write(block);
    }
}

static byte[] Png(SKBitmap image)
{
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    return data.ToArray();
}

static byte[] Dib(SKBitmap image)
{
    var size = image.Width;
    var stream = new MemoryStream();
    var writer = new BinaryWriter(stream);

    writer.Write(40);
    writer.Write(size);
    writer.Write(size * 2); // the colour rows and the mask rows
    writer.Write((short)1);
    writer.Write((short)32);
    writer.Write(new byte[24]);

    // Rows run bottom to top.
    for (var y = size - 1; y >= 0; y--)
    {
        for (var x = 0; x < size; x++)
        {
            var colour = image.GetPixel(x, y);
            writer.Write(colour.Blue);
            writer.Write(colour.Green);
            writer.Write(colour.Red);
            writer.Write(colour.Alpha);
        }
    }

    // The 1-bit mask, for anything that ignores alpha. Each row is padded to four bytes.
    for (var y = size - 1; y >= 0; y--)
    {
        var row = new byte[(size + 31) / 32 * 4];
        for (var x = 0; x < size; x++)
        {
            if (image.GetPixel(x, y).Alpha == 0)
            {
                row[x / 8] |= (byte)(0x80 >> (x % 8));
            }
        }

        writer.Write(row);
    }

    writer.Flush();
    return stream.ToArray();
}

// Every size at actual pixels on dark and on light, then the small ones enlarged without smoothing.
static void WritePreview(string path, List<SKBitmap> images)
{
    using var surface = new SKBitmap(860, 700);
    using var canvas = new SKCanvas(surface);
    using var font = new SKFont(SKTypeface.Default, 13);
    using var paint = new SKPaint { IsAntialias = true };

    var bands = new[] { (Top: 0, Back: "#1C1C1C", Text: "#A1A1AA"), (Top: 300, Back: "#F3F3F3", Text: "#52525B") };
    foreach (var band in bands)
    {
        paint.Color = SKColor.Parse(band.Back);
        canvas.DrawRect(new SKRect(0, band.Top, 860, band.Top + 300), paint);

        var x = 24;
        foreach (var image in images)
        {
            canvas.DrawBitmap(image, x, band.Top + 268 - image.Height);
            paint.Color = SKColor.Parse(band.Text);
            canvas.DrawText($"{image.Width}", x, band.Top + 288, font, paint);
            x += Math.Max(image.Width, 24) + 20;
        }
    }

    paint.Color = SKColor.Parse("#1C1C1C");
    canvas.DrawRect(new SKRect(0, 600, 860, 700), paint);
    var left = 24;
    foreach (var image in images.Where(image => image.Width <= 32))
    {
        using var picture = SKImage.FromBitmap(image);
        var side = image.Width * 3;
        canvas.DrawImage(picture, new SKRect(left, 602, left + side, 602 + side), new SKSamplingOptions(SKFilterMode.Nearest));
        left += side + 28;
    }

    File.WriteAllBytes(path, Png(surface));
}

record Shape(
    SKRect Page, float Radius, float Fold,
    SKRect Hash, float FirstColumn, float SecondColumn, float FirstRow, float SecondRow, float Stroke);
