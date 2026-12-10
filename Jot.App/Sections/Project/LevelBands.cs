using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Jot.Services.Text;

namespace Jot.App.Sections.Project;

/// <summary>
/// Colours behind a text that is laid out with indentation, one colour for each level, so where a group starts and ends can
/// be seen. A group is a stripe in its own colour, the width of one indent, running down the lines inside it, and the lines
/// that are directly in the group are coloured out to the right edge. It sits under the text block it is for, in the same
/// place, and draws from that block's own layout, so it follows the text however it wraps and at whatever zoom.
/// </summary>
public sealed class LevelBands : Control
{
    public static readonly StyledProperty<SelectableTextBlock?> TargetProperty =
        AvaloniaProperty.Register<LevelBands, SelectableTextBlock?>(nameof(Target));

    public static readonly StyledProperty<IndentLevels.Result?> LevelsProperty =
        AvaloniaProperty.Register<LevelBands, IndentLevels.Result?>(nameof(Levels));

    /// <summary>One light colour for each level, going round again after the last. Translucent, so they sit on any background.</summary>
    private static readonly IBrush[] Brushes =
    [
        new SolidColorBrush(Color.FromArgb(0x30, 0x4C, 0x9A, 0xFF)),
        new SolidColorBrush(Color.FromArgb(0x30, 0x45, 0xC4, 0x86)),
        new SolidColorBrush(Color.FromArgb(0x30, 0xF2, 0xB8, 0x4B)),
        new SolidColorBrush(Color.FromArgb(0x30, 0xF0, 0x62, 0x92)),
        new SolidColorBrush(Color.FromArgb(0x30, 0xA7, 0x7B, 0xEA)),
        new SolidColorBrush(Color.FromArgb(0x30, 0x26, 0xC6, 0xDA)),
    ];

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
                // A level is a stripe from where its group's heading starts to where the next level starts, and, for the
                // lines directly in the group, on to the right edge.
                var from = left + (level - 1) * step;
                var to = level == depth ? right : left + level * step;
                context.FillRectangle(Brushes[(level - 1) % Brushes.Length], new Rect(from, y, Math.Max(0, to - from), line.Height));
            }

            y += line.Height;
        }
    }
}
