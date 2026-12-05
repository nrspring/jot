using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Jot.Services.Projects.Interfaces;
using Jot.Services.Projects.Models;

namespace Jot.App.Sections.Project;

/// <summary>
/// A folder or a file in the tree on the left. A folder's contents are read the first time it is expanded.
/// </summary>
public partial class FolderNode : ObservableObject
{
    private readonly IProjectContentService _content;
    private readonly string _projectPath;
    private bool _loaded;

    public FolderNode(IProjectContentService content, string projectPath, string name, string fileName, string relativePath, bool isFolder, bool hasChildren, bool isPlaceholder = false)
    {
        _content = content;
        _projectPath = projectPath;
        Name = name;
        FolderName = fileName;
        RelativePath = relativePath;
        IsFolder = isFolder;
        IsPlaceholder = isPlaceholder;

        // An unread folder holds a stand-in child, so the tree draws an expander for it.
        if (hasChildren)
            Children.Add(new FolderNode(content, projectPath, "…", "…", relativePath, false, false, isPlaceholder: true));
        else
            _loaded = true;
    }

    /// <summary>What the tree shows: the name the user gave a folder, or a note's title, or a file's name.</summary>
    [ObservableProperty]
    private string name = string.Empty;

    /// <summary>The name on disk.</summary>
    public string FolderName { get; }

    /// <summary>Where it is, relative to the project folder. Empty for the project folder itself.</summary>
    public string RelativePath { get; }

    public bool IsFolder { get; }

    public bool IsFile => !IsFolder && !IsPlaceholder;

    public bool IsPlaceholder { get; }

    public ObservableCollection<FolderNode> Children { get; } = [];

    [ObservableProperty]
    private bool isExpanded;

    partial void OnIsExpandedChanged(bool value)
    {
        if (value)
            LoadChildren();
    }

    private FolderNode Create(ProjectEntry entry) =>
        new(_content, _projectPath, entry.DisplayName, entry.Name, entry.RelativePath, entry.IsFolder, entry.HasChildren);

    /// <summary>
    /// Adds something that has just been made, in its place: folders first, then by name. If this folder's contents
    /// haven't been read yet, nothing is needed: reading them later will find it.
    /// </summary>
    public FolderNode? AddChild(ProjectEntry entry)
    {
        if (!_loaded)
            return null;

        var node = Create(entry);
        var index = 0;
        while (index < Children.Count && Compare(Children[index], node) <= 0)
            index++;

        Children.Insert(index, node);
        return node;
    }

    private static int Compare(FolderNode a, FolderNode b) =>
        a.IsFolder != b.IsFolder
            ? (a.IsFolder ? -1 : 1)
            : StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);

    /// <summary>Reads what is inside, once.</summary>
    public void LoadChildren()
    {
        if (_loaded)
            return;

        _loaded = true;
        Children.Clear();
        foreach (var entry in _content.List(_projectPath, RelativePath).Entries)
            Children.Add(Create(entry));
    }
}
