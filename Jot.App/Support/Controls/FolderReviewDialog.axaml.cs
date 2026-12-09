using Avalonia;
using Avalonia.Controls;

namespace Jot.App.Support.Controls;

/// <summary>The question that offers to rename a folder made outside Jot. Used by the Projects page and by a project's page.</summary>
public partial class FolderReviewDialog : UserControl
{
    /// <summary>What the folder is to the page it is asked on: "project" or "folder". The original name is kept as that one's title.</summary>
    public static readonly StyledProperty<string> NounProperty =
        AvaloniaProperty.Register<FolderReviewDialog, string>(nameof(Noun), "folder");

    /// <summary>True to say where the folder is, which only a folder inside a project has to say.</summary>
    public static readonly StyledProperty<bool> ShowsLocationProperty =
        AvaloniaProperty.Register<FolderReviewDialog, bool>(nameof(ShowsLocation));

    public FolderReviewDialog() => InitializeComponent();

    public string Noun
    {
        get => GetValue(NounProperty);
        set => SetValue(NounProperty, value);
    }

    public bool ShowsLocation
    {
        get => GetValue(ShowsLocationProperty);
        set => SetValue(ShowsLocationProperty, value);
    }

    /// <summary>The box the new name is typed in, which takes the cursor when the question opens.</summary>
    public TextBox NameBox => ReviewBox;
}
