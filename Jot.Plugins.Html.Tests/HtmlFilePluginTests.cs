using System.Text;
using System.Text.RegularExpressions;
using Jot.Plugins.Html;

namespace Jot.Plugins.Html.Tests;

public sealed class HtmlFilePluginTests : IDisposable
{
    readonly string _site = Path.Combine(Path.GetTempPath(), "jot-html-" + Guid.NewGuid().ToString("N"));
    readonly string _outside = Path.Combine(Path.GetTempPath(), "jot-html-" + Guid.NewGuid().ToString("N"));
    readonly HtmlFilePlugin _plugin = new();

    public HtmlFilePluginTests()
    {
        Directory.CreateDirectory(Path.Combine(_site, "pages", "img"));
        Directory.CreateDirectory(_outside);
        File.WriteAllBytes(Path.Combine(_site, "pages", "img", "logo.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_outside, "secret.png"), [9, 9, 9]);
        File.WriteAllText(Path.Combine(_site, "pages", "style.css"),
            "@import url(https://evil.example/x.css); p { color: red; background: url(img/logo.png); } i { background: url(https://evil.example/t.png) }");
    }

    public void Dispose()
    {
        Directory.Delete(_site, recursive: true);
        Directory.Delete(_outside, recursive: true);
    }

    string View(string html, string name = "page.html") =>
        _plugin.ViewAsync(new ViewFileArgs(".html", name, Encoding.UTF8.GetBytes(html), "Site", _site, "pages"), default).AsTask().Result;

    // The page without its source section, which holds the file as it was: what was cleaned out is still there to read.
    static string Shown(string whole) =>
        Regex.Replace(whole, "<div id=\"jot-source\">.*?</div>", "", RegexOptions.Singleline);

    const string Hostile =
        "<!DOCTYPE html><html><head><title>T</title><meta http-equiv=\"refresh\" content=\"0; url=https://evil.example\">"
        + "<base href=\"https://evil.example/\"><link rel=\"stylesheet\" href=\"style.css\"><link rel=\"stylesheet\" href=\"https://evil.example/s.css\"><script src=\"https://evil.example/a.js\"></script>"
        + "<style>@import 'https://evil.example/y.css'; h1 { color: blue }</style></head>"
        + "<body onload=\"x()\"><h1 onclick=\"x()\">Hello</h1><script>alert(1)</script><iframe src=\"https://evil.example\"></iframe>"
        + "<img src=\"img/logo.png\" alt=\"logo\"><img src=\"https://evil.example/pixel.gif\"><img src=\"../../outside/secret.png\"><img src=\"data:image/png;base64,AQID\">"
        + "<a href=\"other.html#top\">other</a> <a href=\"https://example.com/a?b=1&amp;c=2\">web</a> <a href=\"javascript:alert(1)\">js</a> <a href=\"../../outside/x.html\">out</a> <a href=\"#here\">here</a>"
        + "<form action=\"https://evil.example/send\"><input name=\"q\"><button formaction=\"https://evil.example\">go</button></form></body></html>";

    // ----- What the plugin says about itself -----

    [Fact]
    public void It_shows_html_and_htm_files()
    {
        Assert.Equal("Web pages", _plugin.Name);
        Assert.Equal([".html", ".htm"], _plugin.Extensions);
    }

    // ----- Taking out what could do harm -----

    [Fact]
    public void The_doctype_is_kept() =>
        Assert.StartsWith("<!DOCTYPE html>", Shown(View(Hostile)));

    [Fact]
    public void Scripts_and_events_are_gone()
    {
        var page = Shown(View(Hostile));

        Assert.DoesNotContain("<script", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alert(1)", page);
        Assert.DoesNotContain("onclick", page);
        Assert.DoesNotContain("onload", page);
    }

    [Fact]
    public void Frames_bases_and_refreshes_are_gone()
    {
        var page = Shown(View(Hostile));

        Assert.DoesNotContain("<iframe", page);
        Assert.DoesNotContain("<base", page);
        Assert.DoesNotContain("refresh", page);
    }

    [Fact]
    public void A_form_sends_nowhere()
    {
        var page = Shown(View(Hostile));

        Assert.DoesNotContain("evil.example/send", page);
        Assert.DoesNotContain("formaction", page);
    }

    [Theory]
    [InlineData("pixel.gif")]
    [InlineData("s.css")]
    [InlineData("y.css")]
    [InlineData("t.png")]
    [InlineData("a.js")]
    public void Nothing_is_loaded_from_the_web(string what) =>
        Assert.DoesNotContain(what, Shown(View(Hostile)));

    [Fact]
    public void A_policy_forbids_everything_that_is_not_put_in_the_page()
    {
        var page = Shown(View(Hostile));

        Assert.Contains("Content-Security-Policy", page);
        Assert.Contains("default-src 'none'", page);
    }

    [Fact]
    public void A_web_import_in_a_style_sheet_is_taken_out() =>
        Assert.DoesNotContain("@import", Shown(View(Hostile)));

    [Fact]
    public void A_style_cannot_end_its_tag_early() =>
        Assert.DoesNotContain("<script>", Shown(View("<style>p { content: '</style><script>x</script>' }</style>")));

    [Fact]
    public void Svg_keeps_its_shapes_but_not_its_script()
    {
        var svg = Shown(View("<svg onload=\"x()\"><script>x()</script><circle r=\"4\"/></svg>"));

        Assert.Contains("<circle", svg);
        Assert.DoesNotContain("onload", svg);
        Assert.DoesNotContain("<script", svg);
    }

    // ----- Putting in what the page needs -----

    [Fact]
    public void A_picture_beside_the_page_is_put_in_as_data()
    {
        var page = Shown(View(Hostile));

        Assert.Contains("src=\"data:image/png;base64,AQID\"", page);
    }

    [Fact]
    public void A_picture_outside_the_project_is_not_put_in() =>
        Assert.DoesNotContain("base64,CQkJ", Shown(View(Hostile)));

    [Fact]
    public void A_style_sheet_is_put_in_with_its_own_pictures()
    {
        var page = Shown(View(Hostile));

        Assert.Contains("color: red", page);
        Assert.Contains("url(data:image/png;base64,AQID)", page);
    }

    [Fact]
    public void A_style_the_page_has_of_its_own_keeps_what_was_safe() =>
        Assert.Contains("h1 { color: blue }", Shown(View(Hostile)));

    // ----- Links -----

    [Fact]
    public void A_link_to_a_file_of_the_project_points_at_that_file()
    {
        var expected = new Uri(Path.Combine(_site, "pages", "other.html")).AbsoluteUri + "#top";

        Assert.Contains($"href=\"{expected}\"", Shown(View(Hostile)));
    }

    [Fact]
    public void A_web_link_and_a_place_in_the_page_stay()
    {
        var page = Shown(View(Hostile));

        Assert.Contains("href=\"https://example.com/a?b=1&amp;c=2\"", page);
        Assert.Contains("href=\"#here\"", page);
    }

    [Fact]
    public void A_script_link_and_a_link_out_of_the_project_go()
    {
        var page = Shown(View(Hostile));

        Assert.DoesNotContain("javascript:", page);
        Assert.DoesNotContain("outside/x.html", page);
        Assert.DoesNotContain("x.html", page);
    }

    // ----- The bar and the source -----

    [Fact]
    public void The_bar_says_what_was_left_out()
    {
        var page = Shown(View(Hostile));

        Assert.Contains("id=\"jot-bar\"", page);
        Assert.Contains("2 scripts removed", page);
        Assert.Contains("from the web not loaded", page);
    }

    [Fact]
    public void The_source_is_a_click_away_and_still_holds_what_was_cleaned_out()
    {
        var whole = View(Hostile);

        Assert.Contains("id=\"jot-source\"", whole);
        Assert.Contains("&lt;h1 onclick=", whole);
        Assert.Contains("href=\"#jot-source\"", Shown(whole));
    }

    [Fact]
    public void A_clean_page_says_nothing_was_left_out() =>
        Assert.Contains("Scripts and anything from the web are not loaded.", View("<p>Just <b>words</b></p>"));

    [Fact]
    public void A_name_in_the_bar_is_escaped() =>
        Assert.Contains("a&lt;b&gt;.html", Shown(View("<p>x</p>", "a<b>.html")));

    // ----- Pages that are not whole -----

    [Fact]
    public void A_fragment_becomes_a_page_without_a_doctype()
    {
        var page = View("<p>Just <b>words</b></p>");

        Assert.Contains("<html>", page);
        Assert.Contains("<head>", page);
        Assert.Contains("<body>", page);
        Assert.Contains("<b>words</b>", page);
        Assert.DoesNotContain("<!DOCTYPE", page);
    }

    [Fact]
    public void An_empty_file_still_gets_a_bar() =>
        Assert.Contains("id=\"jot-bar\"", View(""));

    [Fact]
    public void The_same_file_gives_the_same_page() =>
        Assert.Equal(View(Hostile), View(Hostile));
}
