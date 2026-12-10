using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Jot.Services.Text;

namespace Jot.App.Sections.Project;

/// <summary>
/// Colours behind a text that is laid out with indentation, one colour for each level, so where a group starts and ends can
/// be seen. A group is a stripe, the width of one indent, running down the lines inside it, and the lines
/// that are directly in the group are coloured out to the right edge. It sits under the text block it is for, in the same
/// place, and draws from that block's own layout, so it follows the text however it wraps and at whatever zoom.
/// </summary>
public sealed class LevelBands : Control
{
    public static readonly StyledProperty<SelectableTextBlock?> TargetProperty =
        AvaloniaProperty.Register<LevelBands, SelectableTextBlock?>(nameof(Target));

    public static readonly StyledProperty<IndentLevels.Result?> LevelsProperty =
        AvaloniaProperty.Register<LevelBands, IndentLevels.Result?>(nameof(Levels));

    /// <summary>The colours of the levels: one blue, darker the closer a level is to the outside, lighter the deeper it goes.</summary>
    private const int Shades = 8;

    /// <summary>The band across a line that is directly in a group, one blue for each level.</summary>
    private static readonly IBrush[] Bands = Enumerable.Range(0, Shades).Select(i => (IBrush)new SolidColorBrush(Blue(i, lift: 0))).ToArray();

    /// <summary>The stripe down the inside of a group: the same blue a little brighter, so a group reads as one piece from its first line to its last.</summary>
    private static readonly IBrush[] Spines = Enumerable.Range(0, Shades).Select(i => (IBrush)new SolidColorBrush(Blue(i, lift: 0.06))).ToArray();

    /// <summary>A blue, level 0 the darkest and level 7 the lightest, still dark enough for light text on it.</summary>
    private static Color Blue(int level, double lift)
    {
        var lightness = 0.19 + 0.045 * level + lift;
        return FromHsl(215, 0.52, lightness);
    }

    private static Color FromHsl(double hue, double saturation, double lightness)
    {
        var c = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        var m = lightness - c / 2;
        var (r, g, b) = hue switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private SelectableTextBlock? _watching;

    /// <summary>The text block whose lines are coloured.</summary>
    public SelectableTextBlock? Target
    {
        get => GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    /// <summary>How deep each line of the target's text is. Null for no colours.</summary>
    public IndentLevels.Result? Levels
    {
        get => GetValue(LevelsProperty);
        set => SetValue(LevelsProperty, value);
    }

    static LevelBands()
    {
        AffectsRender<LevelBands>(TargetProperty, LevelsProperty);
        TargetProperty.Changed.AddClassHandler<LevelBands>((bands, _) => bands.Watch());
    }

    private void Watch()
    {
        if (_watching is not null)
            _watching.PropertyChanged -= OnTargetChanged;

        _watching = Target;
        if (_watching is not null)
            _watching.PropertyChanged += OnTargetChanged;
    }

    private void OnTargetChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.BoundsProperty || e.Property == TextBlock.TextProperty || e.Property == TextBlock.FontSizeProperty)
            InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Target is not { } target || Levels is not { } levels || string.IsNullOrEmpty(target.Text))
            return;

        var layout = target.TextLayout;
        var text = target.Text;

        // Where each line of the text starts, so a line of the layout (a wrapped line is several) is found in the levels.
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
                starts.Add(i + 1);
        }

        // Every level's indent is the same number of characters, and the font is one width.
        var characterWidth = new FormattedText("MMMMMMMMMM", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(target.FontFamily), target.FontSize, null).Width / 10;
        var step = levels.Unit * characterWidth;
        var left = target.Bounds.X;
        var top = target.Bounds.Y;
        var right = Bounds.Width;

        var y = top;
        foreach (var line in layout.TextLines)
        {
            var index = starts.BinarySearch(line.FirstTextSourceIndex);
            if (index < 0)
                index = ~index - 1;

            var depth = index >= 0 && index < levels.Depth.Length ? levels.Depth[index] : 0;
            for (var level = 1; level <= depth; level++)
            {
                // A level is a stripe from where its group's heading starts, one indent wide. On the lines directly in the
                // group the colour goes on, lighter, to the right edge.
                var from = left + (level - 1) * step;
                var which = Math.Min(level - 1, Shades - 1);
                context.FillRectangle(Spines[which], new Rect(from, y, step, line.Height));
                if (level == depth)
                    context.FillRectangle(Bands[which], new Rect(from + step, y, Math.Max(0, right - from - step), line.Height));
            }

            y += line.Height;
        }
    }
}
