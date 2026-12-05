using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace NRS.Mvvm.Controls;

/// <summary>
/// Renders a subset of Markdown as Avalonia controls: ATX headings, fenced and indented code,
/// blockquotes, horizontal rules, ordered and unordered lists (nested by indentation), and
/// paragraphs, with inline bold, italic, strikethrough, code and links.
/// <para>
/// Deliberately hand-rolled rather than pulling in a Markdown library: the supported syntax is
/// small and fixed, and this keeps the framework free of a dependency that would have to track
/// Avalonia's own major versions.
/// </para>
/// <para>
/// Colours come from opacity and the inherited foreground rather than named theme resources, so
/// the control renders correctly in any theme without the host having to define brushes.
/// </para>
/// </summary>
public class MarkdownPresenter : StackPanel
{
    public static readonly StyledProperty<string?> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownPresenter, string?>(nameof(Markdown));

    /// <summary>Font sizes for heading levels 1-6, indexed by level - 1.</summary>
    private static readonly double[] HeadingSizes = [24, 20, 17, 15, 14, 13];

    private static readonly FontFamily MonoFont = new("Consolas,Menlo,DejaVu Sans Mono,monospace");

    static MarkdownPresenter()
    {
        MarkdownProperty.Changed.AddClassHandler<MarkdownPresenter>((presenter, _) => presenter.Rebuild());
    }

    public MarkdownPresenter()
    {
        Spacing = 6;
    }

    public string? Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    private void Rebuild()
    {
        Children.Clear();

        if (string.IsNullOrWhiteSpace(Markdown))
            return;

        foreach (var block in BuildBlocks(Markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')))
            Children.Add(block);
    }

    #region Block parsing

    private IEnumerable<Control> BuildBlocks(string[] lines)
    {
        var index = 0;
        while (index < lines.Length)
        {
            var line = lines[index];

            if (string.IsNullOrWhiteSpace(line))
            {
                index++;
                continue;
            }

            var trimmed = line.TrimStart();

            if (IsFenceStart(trimmed))
            {
                yield return BuildCodeBlock(lines, ref index);
                continue;
            }

            if (IsHorizontalRule(trimmed))
            {
                index++;
                yield return BuildHorizontalRule();
                continue;
            }

            if (TryGetHeading(trimmed, out var level, out var headingText))
            {
                index++;
                yield return BuildHeading(level, headingText);
                continue;
            }

            if (trimmed.StartsWith('>'))
            {
                yield return BuildBlockQuote(lines, ref index);
                continue;
            }

            if (IsListItem(line, out _, out _, out _))
            {
                yield return BuildList(lines, ref index);
                continue;
            }

            yield return BuildParagraph(lines, ref index);
        }
    }

    private static bool IsFenceStart(string trimmed) =>
        trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);

    private static bool IsHorizontalRule(string trimmed)
    {
        var condensed = trimmed.Replace(" ", string.Empty);
        return condensed.Length >= 3
            && (condensed.All(c => c == '-') || condensed.All(c => c == '*') || condensed.All(c => c == '_'));
    }

    private static bool TryGetHeading(string trimmed, out int level, out string text)
    {
        level = 0;
        text = string.Empty;

        while (level < trimmed.Length && trimmed[level] == '#')
            level++;

        // "#Foo" without a space is not a heading, and there is no h7.
        if (level is 0 or > 6 || level >= trimmed.Length || trimmed[level] != ' ')
        {
            level = 0;
            return false;
        }

        text = trimmed[(level + 1)..].TrimEnd().TrimEnd('#').TrimEnd();
        return true;
    }

    /// <summary>
    /// Recognises "- item", "* item", "+ item" and "1. item". <paramref name="indent"/> is the
    /// leading whitespace width, which drives nesting depth.
    /// </summary>
    private static bool IsListItem(string line, out int indent, out bool ordered, out string content)
    {
        indent = 0;
        ordered = false;
        content = string.Empty;

        while (indent < line.Length && (line[indent] == ' ' || line[indent] == '\t'))
            indent += line[indent] == '\t' ? 4 : 1;

        var rest = line.TrimStart();
        if (rest.Length < 2)
            return false;

        if ((rest[0] is '-' or '*' or '+') && rest[1] == ' ')
        {
            content = rest[2..].Trim();
            return true;
        }

        var digits = 0;
        while (digits < rest.Length && char.IsDigit(rest[digits]))
            digits++;

        if (digits > 0 && digits + 1 < rest.Length && rest[digits] == '.' && rest[digits + 1] == ' ')
        {
            ordered = true;
            content = rest[(digits + 2)..].Trim();
            return true;
        }

        return false;
    }

    private Control BuildCodeBlock(string[] lines, ref int index)
    {
        var fence = lines[index].TrimStart()[..3];
        index++;

        var code = new StringBuilder();
        while (index < lines.Length && !lines[index].TrimStart().StartsWith(fence, StringComparison.Ordinal))
        {
            code.AppendLine(lines[index]);
            index++;
        }

        // Skip the closing fence when there is one; an unterminated block just runs to the end.
        if (index < lines.Length)
            index++;

        return new Border
        {
            Background = new SolidColorBrush(Colors.Gray, 0.15),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8),
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new TextBlock
                {
                    Text = code.ToString().TrimEnd(),
                    FontFamily = MonoFont,
                    FontSize = 12,
                    TextWrapping = TextWrapping.NoWrap
                }
            }
        };
    }

    private static Control BuildHorizontalRule() => new Border
    {
        Height = 1,
        Margin = new Thickness(0, 4),
        Background = new SolidColorBrush(Colors.Gray, 0.4)
    };

    private Control BuildHeading(int level, string text)
    {
        var block = new TextBlock
        {
            FontSize = HeadingSizes[level - 1],
            FontWeight = level <= 2 ? FontWeight.Bold : FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, level == 1 ? 0 : 4, 0, 0)
        };

        AddInlines(block, text);
        return block;
    }

    private Control BuildBlockQuote(string[] lines, ref int index)
    {
        var quoted = new List<string>();
        while (index < lines.Length && lines[index].TrimStart().StartsWith('>'))
        {
            var stripped = lines[index].TrimStart()[1..];
            quoted.Add(stripped.StartsWith(' ') ? stripped[1..] : stripped);
            index++;
        }

        var inner = new StackPanel { Spacing = 6 };
        foreach (var child in BuildBlocks([.. quoted]))
            inner.Children.Add(child);

        return new Border
        {
            BorderBrush = new SolidColorBrush(Colors.Gray, 0.5),
            BorderThickness = new Thickness(3, 0, 0, 0),
            Padding = new Thickness(8, 2, 0, 2),
            Opacity = 0.85,
            Child = inner
        };
    }

    private Control BuildList(string[] lines, ref int index)
    {
        var panel = new StackPanel { Spacing = 2 };

        // A list runs until a blank line or a line that is not an item. Ordered numbering is
        // tracked per indent level so nested lists restart at 1.
        var counters = new Dictionary<int, int>();

        while (index < lines.Length
            && !string.IsNullOrWhiteSpace(lines[index])
            && IsListItem(lines[index], out var indent, out var ordered, out var content))
        {
            var depth = indent / 2;

            if (ordered)
            {
                counters.TryGetValue(depth, out var current);
                counters[depth] = current + 1;
            }

            // A deeper level starting again should not continue an outer level's numbering.
            foreach (var deeper in counters.Keys.Where(k => k > depth).ToList())
                counters.Remove(deeper);

            var marker = new TextBlock
            {
                Text = ordered ? $"{counters[depth]}." : "•",
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 6, 0),
                MinWidth = ordered ? 18 : 10
            };

            var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
            AddInlines(text, content);

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(depth * 16, 0, 0, 0)
            };
            Grid.SetColumn(marker, 0);
            Grid.SetColumn(text, 1);
            row.Children.Add(marker);
            row.Children.Add(text);

            panel.Children.Add(row);
            index++;
        }

        return panel;
    }

    private Control BuildParagraph(string[] lines, ref int index)
    {
        var text = new StringBuilder();

        // Soft line breaks inside a paragraph are joined, matching Markdown's rules; the
        // paragraph ends at a blank line or at anything that starts a different block.
        while (index < lines.Length && !string.IsNullOrWhiteSpace(lines[index]))
        {
            var trimmed = lines[index].TrimStart();
            if (text.Length > 0
                && (IsFenceStart(trimmed) || IsHorizontalRule(trimmed) || trimmed.StartsWith('>')
                    || TryGetHeading(trimmed, out _, out _) || IsListItem(lines[index], out _, out _, out _)))
            {
                break;
            }

            if (text.Length > 0)
                text.Append(' ');

            text.Append(lines[index].Trim());
            index++;
        }

        var block = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AddInlines(block, text.ToString());
        return block;
    }

    #endregion

    #region Inline parsing

    // Ordered so that the more specific constructs win: code spans swallow their contents, then
    // links, then bold before italic (so "**x**" is not read as an italic "*" pair).
    private static readonly Regex InlinePattern = new(
        @"(?<code>`(?<codeText>[^`]+)`)" +
        @"|(?<link>\[(?<linkText>[^\]]*)\]\((?<linkUrl>[^)\s]+)\))" +
        @"|(?<bold>\*\*(?<boldText>.+?)\*\*|__(?<boldText>.+?)__)" +
        @"|(?<strike>~~(?<strikeText>.+?)~~)" +
        @"|(?<italic>\*(?<italicText>[^*]+?)\*|_(?<italicText>[^_]+?)_)",
        RegexOptions.Compiled);

    private void AddInlines(TextBlock target, string text)
    {
        foreach (var inline in ParseInlines(text))
            target.Inlines?.Add(inline);
    }

    private IEnumerable<Inline> ParseInlines(string text)
    {
        var position = 0;

        foreach (Match match in InlinePattern.Matches(text))
        {
            if (match.Index > position)
                yield return new Run(text[position..match.Index]);

            foreach (var inline in BuildInline(match))
                yield return inline;

            position = match.Index + match.Length;
        }

        if (position < text.Length)
            yield return new Run(text[position..]);
    }

    private IEnumerable<Inline> BuildInline(Match match)
    {
        if (match.Groups["code"].Success)
        {
            yield return new Run(match.Groups["codeText"].Value)
            {
                FontFamily = MonoFont,
                Background = new SolidColorBrush(Colors.Gray, 0.2)
            };
            yield break;
        }

        if (match.Groups["link"].Success)
        {
            yield return BuildLink(match.Groups["linkText"].Value, match.Groups["linkUrl"].Value);
            yield break;
        }

        if (match.Groups["bold"].Success)
        {
            foreach (var inline in ApplyToNested(match.Groups["boldText"].Value, run => run.FontWeight = FontWeight.Bold))
                yield return inline;
            yield break;
        }

        if (match.Groups["strike"].Success)
        {
            foreach (var inline in ApplyToNested(match.Groups["strikeText"].Value, run => run.TextDecorations = TextDecorations.Strikethrough))
                yield return inline;
            yield break;
        }

        foreach (var inline in ApplyToNested(match.Groups["italicText"].Value, run => run.FontStyle = FontStyle.Italic))
            yield return inline;
    }

    /// <summary>
    /// Re-parses the contents of an emphasis span so that nesting works ("**bold with *italic***"),
    /// applying the outer style to each resulting run.
    /// </summary>
    private IEnumerable<Inline> ApplyToNested(string inner, Action<Run> applyStyle)
    {
        foreach (var inline in ParseInlines(inner))
        {
            if (inline is Run run)
                applyStyle(run);

            yield return inline;
        }
    }

    private Inline BuildLink(string label, string url)
    {
        var button = new Button
        {
            Content = new TextBlock
            {
                Text = string.IsNullOrEmpty(label) ? url : label,
                TextDecorations = TextDecorations.Underline,
                Foreground = new SolidColorBrush(Color.FromRgb(0x4F, 0x9D, 0xE8))
            },
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            [ToolTip.TipProperty] = url
        };

        // Launcher rather than Process.Start so the host OS decides how to open the target, and
        // so nothing happens for a URL the platform will not accept.
        button.Click += async (_, _) =>
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel is not null)
                    await topLevel.Launcher.LaunchUriAsync(uri);
            }
        };

        return new InlineUIContainer(button);
    }

    #endregion
}
