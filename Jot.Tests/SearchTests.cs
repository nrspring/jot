namespace Jot.Tests;

public class SearchTests
{
    // Going to a match in an opened file.
    [Fact]
    public void Going_to_a_match_in_an_opened_file()
    {
        {
            string[] lines = ["# Oak order", "", "intro", "one oak board", "oak and elm boards"];
            string Spot(string title, params string[] terms) => ProjectSearch.Spot(lines, title, terms) is { } x ? $"{x.Piece},{x.Start},{x.Length}" : "none";
            Equal("the line with most of the words", "4,0,3", Spot("Oak order", "elm", "oak"));
            Equal("the first of equals, past the title's own heading", "3,4,3", Spot("Oak order", "oak"));
            Equal("a heading that isn't the title counts", "0,2,3", Spot("Something else", "oak"));
            Equal("words only in the title lead nowhere", "none", Spot("Oak order", "order"));
        }
    }

    // Searching every project.
    [Fact]
    public void Searching_every_project()
    {
        Equal("words", "kitchen|plan", string.Join('|', ProjectSearch.Terms("  kitchen   plan ")));
        Equal("a phrase stays together", "the plan|tiles", string.Join('|', ProjectSearch.Terms("\"the plan\" tiles")));
        Equal("a quote not yet closed", "a|b c", string.Join('|', ProjectSearch.Terms("a \"b c")));
        Equal("the same word twice", "Tile", string.Join('|', ProjectSearch.Terms("Tile tile")));
        Equal("nothing but quotes", 0, ProjectSearch.Terms(" \"\" ").Count);

        var searched = Path.Combine(Path.GetTempPath(), "jot-search-" + Guid.NewGuid().ToString("N"));
        try
        {
            var age = 0;
            string Put(string path, string text)
            {
                var full = Path.Combine(searched, path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, text);
                // Each written later than the one before, so "latest first" has an order to be.
                File.SetLastWriteTimeUtc(full, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(age++));
                return full;
            }

            Put("home/plan.md", "# Kitchen plan\n\nOrder the oak worktop.\n");
            Put("home/quotes/folder.json", "{ \"Name\": \"Quotes in\" }");
            Put("home/quotes/joinery.md", "# Joinery\n\n- The **oak** costs more than the kitchen budget.\n");
            Put("home/list.txt", "screws\noak dowels\n");
            Put("home/oak.png", "not text");
            Put("home/page.html", "<p>oak</p>");
            Put("home/.trash/old.md", "oak");
            Put("home/plugins/Thing/oak.txt", "oak");
            Put("home/plan.assets/oak.txt", "oak");
            Put("home/project.json", "{ \"Name\": \"oak\" }");
            Put("garden/beds.md", "# Raised beds\n\nOak sleepers.\n");

            var projects = new[]
            {
                new ProjectInfo("Home Renovation", "home", Path.Combine(searched, "home"), DateTime.Now, true),
                new ProjectInfo("Oak Garden", "garden", Path.Combine(searched, "garden"), DateTime.Now, true),
            };
            var search = new ProjectSearch(new ProjectContentService(useRecycleBin: false));
            var hits = new List<SearchHit>();

            SearchSummary Find(string query)
            {
                hits.Clear();
                return search.Run(projects, query, hits.Add);
            }

            static string Shown(IReadOnlyList<MatchRun> runs) => string.Concat(runs.Select(x => x.IsMatch ? $"[{x.Text}]" : x.Text));

            string Names() => string.Join(", ", hits.Select(x => x.RelativePath?.Replace('\\', '/') ?? x.Project.Name));

            Find("oak");
            Equal("projects, then names, then text latest first, without hidden things or web pages' text",
                "Oak Garden, oak.png, beds.md, list.txt, quotes/joinery.md, plan.md", Names());
            Equal("a project's own page of results has no file", true, hits[0].RelativePath is null);
            Equal("the line that matched", "The **[oak]** costs more than the kitchen budget.", Shown(hits.Single(x => x.RelativePath?.EndsWith("joinery.md") == true).Snippet));
            Equal("the folder's title", "Quotes in", string.Join('/', hits.Single(x => x.RelativePath?.EndsWith("joinery.md") == true).Folder));

            Find("KITCHEN oak");
            Equal("every word, wherever it is", "quotes/joinery.md, plan.md", Names());
            Equal("a title is marked", "[Kitchen] plan", Shown(hits[1].Title));
            Equal("with a line for the other word", "Order the [oak] worktop.", Shown(hits[1].Snippet));
            Find("joinery oak");
            Equal("words split between title and text", "quotes/joinery.md", Names());
            Find("kitchen plan");
            Equal("a title with every word, and no line to add", "[Kitchen] [plan]|0", $"{Shown(hits[0].Title)}|{hits[0].Snippet.Count}");
            Find("\"oak worktop\"");
            Equal("a phrase", "plan.md", Names());
            Find("md");
            Equal("a note's extension isn't its name", "", Names());
            // A file of another kind is searched only when a text format plugin says it is text.
            Put("home/notes.json", "{ \"wood\": \"oak beams\" }");
            Put("home/notes.log", "oak in the log");
            Find("oak");
            Equal("another kind of file is found by name only without a plugin", false, hits.Any(x => x.RelativePath?.EndsWith("notes.json") == true));
            var withPlugin = new ProjectSearch(new ProjectContentService(useRecycleBin: false), null, path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
            hits.Clear();
            withPlugin.Run(projects, "oak", hits.Add);
            Equal("a file a plugin calls text is searched", true, hits.Any(x => x.RelativePath?.EndsWith("notes.json") == true));
            Equal("and one it doesn't isn't", false, hits.Any(x => x.RelativePath?.EndsWith("notes.log") == true));
            File.Delete(Path.Combine(searched, "home", "notes.json"));
            File.Delete(Path.Combine(searched, "home", "notes.log"));

            Find("renovation");
            Equal("a project by name", "Home Renovation", Names());
            Equal("no words, no results", 0, Find("  ").Found);

            Put("home/long.md", "# Long\n\n" + new string('a', 300) + " walnut " + new string('b', 300));
            Find("walnut");
            var cut = Shown(hits[0].Snippet);
            Equal("a long line is cut around the match", true, cut.StartsWith('…') && cut.EndsWith('…') && cut.Contains("[walnut]") && cut.Length < 180);

            Put("home/huge.txt", "walnut " + new string('x', ProjectContentService.MaxViewableBytes));
            Find("walnut");
            Equal("a file too large to show isn't read", "long.md", Names());

            var online = Put("home/cloud.md", "# Heading in the cloud\n\nwalnut\n");
            File.SetAttributes(online, FileAttributes.Offline);
            if (File.GetAttributes(online).HasFlag(FileAttributes.Offline))
            {
                Equal("a file kept online isn't read", 1, Find("walnut").OnlineOnly);
                Equal("so its text isn't found", "long.md", Names());
                Find("cloud");
                Equal("but its name is", "cloud.md", Names());
                Equal("with no title or line read from it", "[cloud]|0", $"{Shown(hits[0].Title)}|{hits[0].Snippet.Count}");
            }

            for (var i = 0; i <= ProjectSearch.MaxResults; i++)
                Put($"home/many/{i}.txt", "elm");

            var summary = Find("elm");
            Equal("stops at the most it gives", $"{ProjectSearch.MaxResults}|True", $"{hits.Count}|{summary.Stopped}");

            var stop = new CancellationTokenSource();
            stop.Cancel();
            var cancelled = false;
            try
            {
                search.Run(projects, "elm", hits.Add, stop.Token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            Equal("can be called off", true, cancelled);

            // What a search has read is kept, and read again only for a file that has changed.
            var cache = new SearchTextCache();
            var cached = new ProjectSearch(new ProjectContentService(useRecycleBin: false), cache);
            var cachedHits = new List<SearchHit>();
            string Cached(string query)
            {
                cachedHits.Clear();
                cached.Run(projects, query, cachedHits.Add);
                return string.Join(", ", cachedHits.Select(x => x.RelativePath?.Replace('\\', '/') ?? x.Project.Name));
            }

            var before = Cached("walnut");
            Equal("the same words again, from what was kept", before, Cached("walnut"));
            var tool = Put("home/tools.md", "# Tools\n\nwalnut mallet\n");
            Equal("a new file is found", true, Cached("walnut").Contains("tools.md"));
            File.WriteAllText(tool, "# Tools\n\nbeech mallet and a few more words\n");
            File.SetLastWriteTimeUtc(tool, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
            Equal("a file that has changed is read again", false, Cached("walnut").Contains("tools.md"));
            Equal("and its new text is found", true, Cached("beech").Contains("tools.md"));
            cache.Clear();
            Equal("a cleared cache reads again and finds the same", before.Contains("long.md"), Cached("walnut").Contains("long.md"));
            Find("oak");
            Equal("the same results, in the same order, with or without what was kept", Names(), Cached("oak"));
            Equal("and again from what is kept", Names(), Cached("oak"));
        }
        finally
        {
            Directory.Delete(searched, recursive: true);
        }
    }
}
