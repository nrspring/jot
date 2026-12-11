namespace Jot.Tests;

public class PluginDispatcherTests
{
    // Plugins are asked together, and one that keeps not answering is left out for a while.
    [Fact]
    public void Plugins_are_asked_together()
    {
        var pluginRoot = Directory.CreateTempSubdirectory("jot-plugin-asks-").FullName;
        try
        {
            var pluginConfig = new TestConfig(pluginRoot);
            var pluginSettings = new SettingsService(pluginConfig);
            pluginSettings.SetNotesRoot(pluginRoot);
            var pluginLog = new PluginLog(new LogFolder(pluginConfig, pluginSettings));
            var catalog = new PluginCatalog(pluginConfig, pluginSettings, new NoPluginUi(), pluginLog, new NoApprovals());
            var activity = new PluginActivity();
            var clock = DateTime.UtcNow;
            var dispatcher = new PluginDispatcher(catalog, pluginLog, activity)
            {
                AskLimit = TimeSpan.FromMilliseconds(500),
                ShowAfter = TimeSpan.FromMilliseconds(120),
                BenchTime = TimeSpan.FromMinutes(5),
                Clock = () => clock,
            };

            var place = new PluginPlace(PluginScope.Root, pluginRoot);
            var noteFolder = Path.Combine(pluginRoot, "house");
            var saving = new NoteSavingArgs("House", noteFolder, "plan.md", Path.Combine(noteFolder, "plan.md"), false);

            LoadedPlugin Load(TestPlugin plugin) => new(plugin, nameof(TestPlugin), new PluginInfo(
                Path.Combine(pluginRoot, "plugins", plugin.Name), plugin.Name, null, PluginStatus.Loaded, null,
                PluginLoader.FindOverriddenHooks(typeof(TestPlugin)), [], place));

            var waits = new List<PluginWait?>();
            var waitTexts = new List<string?>();
            var notices = new List<string>();
            activity.WaitChanged += wait => { lock (waits) { waits.Add(wait); waitTexts.Add(wait?.Text); } };
            activity.Noticed += notice => { lock (notices) notices.Add(notice.Message); };

            // Answers that come quickly are never shown. The first call is made once beforehand, so the machine's warming up
            // isn't counted as waiting.
            var quick = new TestPlugin("Quick", TimeSpan.Zero);
            catalog.Active = [Load(quick)];
            dispatcher.NoteSavingAsync(saving).AsTask().Wait();
            waits.Clear();
            waitTexts.Clear();
            Equal("a quick plugin has no objection", null, dispatcher.NoteSavingAsync(saving).AsTask().Result);
            Equal("and the footer is never told", 0, waits.Count);

            // A slow one is shown while it is waited for, and is gone when it answers.
            var slow = new TestPlugin("Slow", TimeSpan.FromMilliseconds(200), veto: "Not today.");
            catalog.Active = [Load(slow)];
            var vetoed = dispatcher.NoteSavingAsync(saving).AsTask().Result;
            Equal("a slow plugin's no is passed on", "Slow: Not today.", vetoed?.Message);
            Equal("the footer was told when it began and when it ended", true, waits.Count >= 2 && waits[0] is not null && waits[^1] is null);
            Equal("and said who and what for", "Waiting for Slow before saving…", waitTexts[0]);

            // They are asked together, and the first no in load order wins.
            waits.Clear();
            var first = new TestPlugin("First", TimeSpan.FromMilliseconds(250));
            var second = new TestPlugin("Second", TimeSpan.FromMilliseconds(250), veto: "No from the second.");
            var third = new TestPlugin("Third", TimeSpan.FromMilliseconds(250), veto: "No from the third.");
            catalog.Active = [Load(first), Load(second), Load(third)];
            var clockStart = System.Diagnostics.Stopwatch.StartNew();
            var together = dispatcher.NoteSavingAsync(saving).AsTask().Result;
            clockStart.Stop();
            Equal("the first no in load order wins", "Second: No from the second.", together?.Message);
            Equal("and they were asked together, not one after another", true, clockStart.ElapsedMilliseconds < 650);
            Equal("every one was asked", "1 1 1", $"{first.Asked} {second.Asked} {third.Asked}");

            // The user can stop waiting.
            waits.Clear();
            notices.Clear();
            var stuck = new TestPlugin("Stuck", TimeSpan.FromSeconds(30));
            var patient = new PluginDispatcher(catalog, pluginLog, activity) { AskLimit = TimeSpan.FromSeconds(20), ShowAfter = TimeSpan.FromMilliseconds(60), Clock = () => clock };
            catalog.Active = [Load(stuck)];
            activity.WaitChanged += wait => wait?.Skip();
            clockStart.Restart();
            var skipped = patient.NoteSavingAsync(saving).AsTask().Result;
            clockStart.Stop();
            Equal("skipping lets the action go ahead", null, skipped);
            Equal("without waiting out the time limit", true, clockStart.ElapsedMilliseconds < 5000);
            Equal("and says so", true, notices.Count == 1 && notices[0].Contains("you stopped waiting"));

            // A plugin that misses answers twice in a row is left out, and asked again later.
            var hung = new TestPlugin("Hung", TimeSpan.FromSeconds(30));
            var benchActivity = new PluginActivity();
            var benchNotices = new List<string>();
            benchActivity.Noticed += notice => benchNotices.Add(notice.Message);
            var steady = new PluginDispatcher(catalog, pluginLog, benchActivity)
            {
                AskLimit = TimeSpan.FromMilliseconds(200),
                ShowAfter = TimeSpan.FromSeconds(10),
                BenchTime = TimeSpan.FromMinutes(5),
                Clock = () => clock,
            };
            catalog.Active = [Load(hung)];

            Equal("a plugin that doesn't answer is no objection", null, steady.NoteSavingAsync(saving).AsTask().Result);
            Equal("and the first miss says so", true, benchNotices.Count == 1 && benchNotices[0].Contains("didn't answer within 0.2 seconds") && benchNotices[0].Contains("went ahead without it"));
            Equal("the second is skipped from then on", null, steady.NoteSavingAsync(saving).AsTask().Result);
            Equal("and says for how long", true, benchNotices.Count == 2 && benchNotices[1].Contains("skipped for 5 minutes"));
            Equal("it was asked both times", 2, hung.Asked);

            clockStart.Restart();
            steady.NoteSavingAsync(saving).AsTask().Wait();
            clockStart.Stop();
            Equal("while it is left out it isn't asked", 2, hung.Asked);

            clock += TimeSpan.FromMinutes(6);
            hung.Delay = TimeSpan.Zero;
            steady.NoteSavingAsync(saving).AsTask().Wait();
            Equal("after the time it is asked again", 3, hung.Asked);

            hung.Delay = TimeSpan.FromSeconds(30);
            steady.NoteSavingAsync(saving).AsTask().Wait();
            steady.NoteSavingAsync(saving).AsTask().Wait();
            Equal("and one answer in time wipes the slate, so one miss doesn't bench it", 5, hung.Asked);

            // What a plugin says it did is passed on, cleaned up, and nothing is said when it did nothing.
            var told = new List<PluginReport>();
            var reportActivity = new PluginActivity();
            reportActivity.Reported += report => { lock (told) told.Add(report); };
            var reporting = new PluginDispatcher(catalog, pluginLog, reportActivity);
            var doer = new ReportingPlugin("Doer");
            catalog.Active = [LoadReporting(doer)];
            var updated = new NoteArgs("House", noteFolder, "plan.md", Path.Combine(noteFolder, "plan.md"));

            LoadedPlugin LoadReporting(ReportingPlugin plugin) => new(plugin, nameof(ReportingPlugin), new PluginInfo(
                Path.Combine(pluginRoot, "plugins", plugin.Name), plugin.Name, null, PluginStatus.Loaded, null,
                PluginLoader.FindOverriddenHooks(typeof(ReportingPlugin)), [], place));

            void Update(string? says)
            {
                doer.Says = says;
                var before = doer.Called;
                reporting.NoteUpdated(updated);
                SpinWait.SpinUntil(() => doer.Called > before, 3000);
                Thread.Sleep(80);
            }

            Update("Added a line to Activity");
            Equal("what a plugin did is passed on with its name", "Doer|Added a line to Activity", told.Count == 1 ? $"{told[0].PluginName}|{told[0].What}" : $"{told.Count} reports");
            Update(null);
            Update("   ");
            Equal("nothing is said when it did nothing, or nothing in words", 1, told.Count);
            Update("Two lines\nand a break");
            Equal("line breaks become spaces", "Two lines and a break", told[^1].What);
            Update(new string('x', 500));
            Equal("a long report is cut", PluginActivity.LongestReport, told[^1].What.Length);
            Equal("and ends with a mark that it was", '…', told[^1].What[^1]);
        }
        finally
        {
            Directory.Delete(pluginRoot, recursive: true);
        }
    }
}
