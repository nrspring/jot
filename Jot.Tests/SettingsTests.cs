namespace Jot.Tests;

public class SettingsTests
{
    // Settings are written whole or not at all.
    [Fact]
    public void Settings_are_written_whole_or_not_at_all()
    {
        var settingsFolder = Directory.CreateTempSubdirectory("jot-settings-").FullName;
        try
        {
            var config = new TestConfig(settingsFolder);
            var settings = new SettingsService(config);
            var firstNotes = Directory.CreateDirectory(Path.Combine(settingsFolder, "notes-one")).FullName;
            var secondNotes = Path.Combine(settingsFolder, "notes-two");

            SettingsService ReadBack()
            {
                var again = new SettingsService(config);
                again.Load();
                return again;
            }

            // A temporary file left by an earlier write that was cut short.
            File.WriteAllText(config.SettingsFilePath + ".tmp", "{ half a fi");
            Equal("the notes folder is saved", true, settings.SetNotesRoot(firstNotes).Succeeded);
            Equal("in a file that can be read back", firstNotes, ReadBack().NotesRoot);
            Equal("with no temporary file left", false, File.Exists(config.SettingsFilePath + ".tmp"));

            Equal("a second change is saved too", true, settings.SetNotesRoot(secondNotes).Succeeded);
            Equal("replacing the first", secondNotes, ReadBack().NotesRoot);

            // How often to look for changes made by other programs.
            double Seconds() => ReadBack().OutsideChangeCheckEvery.TotalSeconds;
            Equal("looks every 10 seconds unless told otherwise", 10.0, Seconds());
            File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 30 }");
            Equal("a setting is taken", 30.0, Seconds());
            File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 0 }");
            Equal("never so often that the disk is read all the time", 2.0, Seconds());
            File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 999999 }");
            Equal("or so seldom that changes are never seen", 600.0, Seconds());
            File.WriteAllText(config.SettingsFilePath, "{ \"NotesRoot\": null }");
            Equal("a settings file from before has the usual 10", 10.0, Seconds());

            File.WriteAllText(config.SettingsFilePath, "{ \"OutsideChangeCheckSeconds\": 45 }");
            var exported = Path.Combine(settingsFolder, "exported.json");
            ReadBack().Export(exported);
            Equal("it is exported with the rest", true, File.ReadAllText(exported).Contains("\"OutsideChangeCheckSeconds\": 45"));
            var importing = ReadBack();
            File.WriteAllText(exported, "{ \"OutsideChangeCheckSeconds\": 20 }");
            importing.Import(exported);
            Equal("and imported, and kept", "20|20", $"{importing.OutsideChangeCheckEvery.TotalSeconds}|{Seconds()}");

            // Set from the Administration page.
            var setting = ReadBack();
            Equal("it can be set", true, setting.SetOutsideChangeCheckSeconds(25).Succeeded);
            Equal("and is kept for the next start", "25|25", $"{setting.OutsideChangeCheckSeconds}|{Seconds()}");
            setting.SetOutsideChangeCheckSeconds(1);
            Equal("too short is brought up to the least", 2, setting.OutsideChangeCheckSeconds);
            setting.SetOutsideChangeCheckSeconds(100000);
            Equal("too long is brought down to the most", 600, setting.OutsideChangeCheckSeconds);
            Equal("and the file holds the brought-in value", 600.0, Seconds());
        }
        finally
        {
            Directory.Delete(settingsFolder, recursive: true);
        }
    }
}
