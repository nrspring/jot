using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Jot.App.Support.Styles;

namespace Jot.App.Sections.Project;

/// <summary>A copy button in the corner of each block of code in a formatted note: one click puts the whole block on the clipboard.</summary>
public partial class ProjectView
{
    private const string CodeCopyHost = "CodeCopyHost";

    /// <summary>
    /// Puts a copy button over each block of code that doesn't have one yet. The viewer makes its controls afresh whenever its
    /// text changes, so this is done each time they are drawn. The button shows only while the mouse is over the block.
    /// </summary>
    private static void AddCodeCopyButtons(Visual viewer)
    {
        var frames = viewer.GetVisualDescendants()
            .OfType<Border>()
            .Where(x => x.Classes.Contains("CodeBlock") && x.Child is { } child && !child.Classes.Contains(CodeCopyHost))
            .ToList();

        foreach (var frame in frames)
        {
            var content = frame.Child!;
            var code = content as TextBlock ?? content.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(IsCode);
            if (code is null)
                continue;

            // Long lines wrap onto the next line, instead of running off the side under a scroll bar.
            code.TextWrapping = TextWrapping.Wrap;
            foreach (var scroller in frame.GetVisualDescendants().OfType<ScrollViewer>())
                scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

            var icon = new PathIcon { Data = JotIcons.Copy };
            var button = new Button
            {
                Content = icon,
                Classes = { "ghost", "tool" },
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -2, -4, 0),
                Opacity = 0,
                Focusable = false
            };
            ToolTip.SetTip(button, "Copy code");

            var copied = 0;
            button.Click += async (_, e) =>
            {
                e.Handled = true;
                if (TopLevel.GetTopLevel(button)?.Clipboard is not { } clipboard)
                    return;

                await clipboard.SetTextAsync((code.Text ?? string.Empty).TrimEnd('\r', '\n'));

                // A tick for a moment, to say it worked.
                var mine = ++copied;
                icon.Data = JotIcons.CheckCircle;
                await Task.Delay(1500);
                if (mine == copied)
                    icon.Data = JotIcons.Copy;
            };

            // Taken out of the frame before it goes into the grid that holds both.
            frame.Child = null;
            // Room at the right for the button, so it never sits over the text.
            content.Margin = new Thickness(0, 0, 24, 0);
            var host = new Grid { Background = Brushes.Transparent, Classes = { CodeCopyHost } };
            host.Children.Add(content);
            host.Children.Add(button);
            host.PointerEntered += (_, _) => button.Opacity = 1;
            host.PointerExited += (_, _) => button.Opacity = 0;
            frame.Child = host;
        }
    }
}
