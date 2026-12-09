using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Jot.Services.Search;

namespace Jot.App.Sections.Home;

/// <summary>A line of text with what was searched for marked in it.</summary>
public class HighlightedText : TextBlock
{
    public static readonly StyledProperty<IReadOnlyList<MatchRun>?> RunsProperty =
        AvaloniaProperty.Register<HighlightedText, IReadOnlyList<MatchRun>?>(nameof(Runs));

    public IReadOnlyList<MatchRun>? Runs
    {
        get => GetValue(RunsProperty);
        set => SetValue(RunsProperty, value);
    }

    // Styled as any other line of text.
    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != RunsProperty)
            return;

        var highlight = Application.Current is { } app && app.TryGetResource("HighlightBrush", app.ActualThemeVariant, out var brush)
            ? brush as IBrush
            : null;

        Inlines ??= [];
        Inlines.Clear();
        foreach (var run in Runs ?? [])
            Inlines.Add(run.IsMatch ? new Run(run.Text) { Background = highlight } : new Run(run.Text));
    }
}
