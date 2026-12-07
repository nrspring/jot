namespace Jot.App.Sections.Project;

/// <summary>How much bigger or smaller than usual a document's text is drawn. One setting for every tab.</summary>
public static class NoteZoom
{
    private const double Smallest = 0.5;
    private const double Largest = 3;

    private static double _level = 1;

    public static event Action? Changed;

    /// <summary>1 is the usual size.</summary>
    public static double Level
    {
        get => _level;
        set
        {
            var level = double.IsFinite(value) ? Math.Clamp(value, Smallest, Largest) : 1;

            // Zooming in and back out leaves a hair over or under, which would not quite be the usual size.
            if (Math.Abs(level - 1) < 0.001)
                level = 1;

            if (level == _level)
                return;

            _level = level;
            Changed?.Invoke();
        }
    }
}
