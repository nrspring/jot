using System.Globalization;
using Jot.App;
using Jot.App.MainWindow;
using Jot.App.Sections.Project;
using Jot.App.Support.Converters;
using Jot.App.Support.Services;

namespace Jot.Tests.App;

public class AppLogicTests
{
    // ----- How long ago -----

    static readonly RelativeTimeConverter Converter = new();

    static string? Say(object? value, object? prefix = null) =>
        (string?)Converter.Convert(value, typeof(string), prefix, CultureInfo.GetCultureInfo("en-US"));

    [Fact]
    public void Today_and_the_future_are_today()
    {
        Assert.Equal("today", Say(DateTime.Now));
        Assert.Equal("today", Say(DateTime.Today));
        Assert.Equal("today", Say(DateTime.Today.AddHours(23)));
        Assert.Equal("today", Say(DateTime.Today.AddDays(3)));
    }

    [Fact]
    public void Yesterday_is_yesterday_even_late_in_the_day()
    {
        Assert.Equal("yesterday", Say(DateTime.Today.AddDays(-1)));
        Assert.Equal("yesterday", Say(DateTime.Today.AddDays(-1).AddHours(23).AddMinutes(59)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    public void Up_to_six_days_ago_are_counted(int days) =>
        Assert.Equal($"{days} days ago", Say(DateTime.Today.AddDays(-days)));

    [Fact]
    public void A_week_ago_or_more_is_a_date_with_the_year_only_when_it_is_not_this_one()
    {
        var recent = DateTime.Today.AddDays(-9);
        var old = DateTime.Today.AddYears(-2);

        Assert.Equal(recent.Year == DateTime.Today.Year ? recent.ToString("MMM d", CultureInfo.GetCultureInfo("en-US")) : recent.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US")), Say(recent));
        Assert.Equal(old.ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US")), Say(old));
        Assert.Contains((DateTime.Today.Year - 2).ToString(), Say(old));
    }

    [Fact]
    public void A_date_follows_the_culture_it_is_asked_in()
    {
        var old = new DateTime(2020, 3, 5);

        var german = (string?)Converter.Convert(old, typeof(string), null, CultureInfo.GetCultureInfo("de-DE"));

        Assert.Contains("2020", german);
        Assert.Contains("Mär", german);
    }

    [Theory]
    [InlineData("Modified", "Modified today")]
    [InlineData("", "today")]
    [InlineData(null, "today")]
    public void A_prefix_goes_before_the_words(string? prefix, string expected) =>
        Assert.Equal(expected, Say(DateTime.Now, prefix));

    [Fact]
    public void Something_that_is_not_a_time_says_nothing()
    {
        Assert.Null(Say(null));
        Assert.Null(Say("yesterday"));
        Assert.Null(Say(42));
        Assert.Null(Say(DateTimeOffset.Now));
    }

    [Fact]
    public void A_time_cannot_be_read_back_from_its_words() =>
        Assert.Throws<NotSupportedException>(() => Converter.ConvertBack("today", typeof(DateTime), null, CultureInfo.InvariantCulture));

    // ----- Zoom -----

    [Fact]
    public void Zoom_is_kept_between_half_and_three_times_and_the_usual_size_is_exact()
    {
        try
        {
            NoteZoom.Level = 1;

            NoteZoom.Level = 1.5;
            Assert.Equal(1.5, NoteZoom.Level);

            NoteZoom.Level = 100;
            Assert.Equal(3, NoteZoom.Level);

            NoteZoom.Level = -4;
            Assert.Equal(0.5, NoteZoom.Level);

            NoteZoom.Level = 0.1;
            Assert.Equal(0.5, NoteZoom.Level);

            NoteZoom.Level = 1.0004;
            Assert.Equal(1, NoteZoom.Level);

            NoteZoom.Level = 0.9996;
            Assert.Equal(1, NoteZoom.Level);
        }
        finally
        {
            NoteZoom.Level = 1;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void A_zoom_that_is_not_a_number_is_the_usual_size(double value)
    {
        try
        {
            NoteZoom.Level = 2;

            NoteZoom.Level = value;

            Assert.Equal(1, NoteZoom.Level);
        }
        finally
        {
            NoteZoom.Level = 1;
        }
    }

    [Fact]
    public void A_change_of_zoom_is_announced_once_and_no_change_is_not()
    {
        var changes = 0;
        void Count() => changes++;
        NoteZoom.Level = 1;
        NoteZoom.Changed += Count;
        try
        {
            NoteZoom.Level = 2;
            NoteZoom.Level = 2;
            NoteZoom.Level = 2.0001;
            NoteZoom.Level = 1;
            NoteZoom.Level = 1;

            Assert.Equal(3, changes);
        }
        finally
        {
            NoteZoom.Changed -= Count;
            NoteZoom.Level = 1;
        }
    }

    [Fact]
    public void A_zoom_past_the_most_is_no_change_when_it_is_at_the_most_already()
    {
        var changes = 0;
        void Count() => changes++;
        try
        {
            NoteZoom.Level = 3;
            NoteZoom.Changed += Count;

            NoteZoom.Level = 50;

            Assert.Equal(0, changes);
        }
        finally
        {
            NoteZoom.Changed -= Count;
            NoteZoom.Level = 1;
        }
    }

    // ----- The shortcuts list -----

    [Fact]
    public void Every_shortcut_group_has_a_title_and_shortcuts()
    {
        Assert.NotEmpty(ShortcutHelp.Groups);
        Assert.All(ShortcutHelp.Groups, group =>
        {
            Assert.False(string.IsNullOrWhiteSpace(group.Title));
            Assert.NotEmpty(group.Items);
        });
    }

    [Fact]
    public void Every_shortcut_says_its_keys_and_what_it_does()
    {
        var items = ShortcutHelp.Groups.SelectMany(x => x.Items).ToList();

        Assert.All(items, item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Keys));
            Assert.False(string.IsNullOrWhiteSpace(item.What));
        });
    }

    [Fact]
    public void No_keys_are_listed_twice_and_no_group_is()
    {
        var keys = ShortcutHelp.Groups.SelectMany(x => x.Items).Select(x => x.Keys).ToList();
        var titles = ShortcutHelp.Groups.Select(x => x.Title).ToList();

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(titles.Count, titles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData("Ctrl+S")]
    [InlineData("Ctrl+E")]
    [InlineData("Ctrl+T")]
    [InlineData("Ctrl+W")]
    [InlineData("Ctrl+P")]
    [InlineData("F1")]
    [InlineData("F2")]
    public void The_main_shortcuts_are_listed(string keys) =>
        Assert.Contains(ShortcutHelp.Groups.SelectMany(x => x.Items), x => x.Keys == keys);

    // ----- The new-file menu -----

    [Fact]
    public void A_note_choice_has_no_plugin_file_type()
    {
        var choice = new NewFileChoice("Note", null);

        Assert.Equal("Note", choice.Label);
        Assert.Null(choice.Type);
        Assert.Equal(new NewFileChoice("Note", null), choice);
    }

    // ----- The version -----

    [Fact]
    public void The_version_is_a_v_and_three_numbers() =>
        Assert.Matches(@"^V\d+\.\d+\.\d+$", VersionInfo.VERSION);

    [Fact]
    public void The_version_reads_as_a_version_number() =>
        Assert.True(Version.TryParse(VersionInfo.VERSION.TrimStart('V'), out _));

    // ----- Where Jot keeps its settings -----

    static T WithDataVariable<T>(string? value, Func<AppConfig, T> read)
    {
        var previous = Environment.GetEnvironmentVariable(AppConfig.DataLocationVariable);
        try
        {
            Environment.SetEnvironmentVariable(AppConfig.DataLocationVariable, value);
            return read(new AppConfig());
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppConfig.DataLocationVariable, previous);
        }
    }

    [Fact]
    public void A_variable_moves_where_jot_keeps_its_settings()
    {
        var folder = Path.Combine(Path.GetTempPath(), "jot-config-never-made");

        var config = WithDataVariable(folder, x => (x.DataLocation, x.SettingsFilePath));

        Assert.Equal(folder, config.DataLocation);
        Assert.Equal(Path.Combine(folder, "settings.json"), config.SettingsFilePath);
        Assert.False(Directory.Exists(folder));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_variable_settings_are_kept_in_the_users_application_data(string? value)
    {
        var location = WithDataVariable(value, x => x.DataLocation);

        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jot"), location);
    }

    [Fact]
    public void The_settings_file_is_in_the_data_folder_and_the_suggested_notes_are_in_documents()
    {
        var (settings, data, suggested) = WithDataVariable(Path.Combine(Path.GetTempPath(), "x-jot"), x => (x.SettingsFilePath, x.DataLocation, x.SuggestedNotesRoot));

        Assert.Equal(Path.Combine(data, "settings.json"), settings);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Jot"), suggested);
    }

    [Fact]
    public void The_apps_version_is_the_one_in_the_version_file()
    {
        var version = WithDataVariable(null, x => x.Version);

        Assert.Equal(Version.Parse(VersionInfo.VERSION.TrimStart('V')), version);
    }
}
