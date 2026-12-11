using Jot.Plugins.CommonTextFormats;

namespace Jot.Plugins.CommonTextFormats.Tests;

public class CommonTextFormatsPluginTests
{
    readonly CommonTextFormatsPlugin _formats = new();

    static string? Unix(string? text) => text?.Replace("\r\n", "\n");

    string? Layout(string extension, string text) => Unix(_formats.FormatForReading(extension, text));

    // ----- What the plugin says about itself -----

    [Fact]
    public void It_has_a_name() =>
        Assert.Equal("Common text formats", _formats.Name);

    [Theory]
    [InlineData(".json")]
    [InlineData(".csv")]
    [InlineData(".xml")]
    [InlineData(".yaml")]
    [InlineData(".yml")]
    [InlineData(".log")]
    public void It_lists_the_common_text_formats(string extension) =>
        Assert.Contains(extension, _formats.Extensions);

    [Theory]
    [InlineData(".md")]
    [InlineData(".txt")]
    [InlineData(".png")]
    [InlineData(".pdf")]
    public void It_lists_none_that_Jot_shows_itself(string extension) =>
        Assert.DoesNotContain(extension, _formats.Extensions);

    [Fact]
    public void Every_extension_is_a_dot_and_lower_case_letters_or_digits_and_is_listed_once()
    {
        Assert.All(_formats.Extensions, x => Assert.Matches(@"^\.[a-z0-9]{1,10}$", x));
        Assert.Equal(_formats.Extensions.Count, _formats.Extensions.Distinct().Count());
    }

    [Fact]
    public void Tables_and_levels_are_among_the_extensions()
    {
        Assert.Equal([".csv", ".tsv"], _formats.TableExtensions);
        Assert.Equal([".json", ".xml", ".yaml", ".yml"], _formats.LevelExtensions);
        Assert.All(_formats.TableExtensions.Concat(_formats.LevelExtensions), x => Assert.Contains(x, _formats.Extensions));
    }

    // ----- JSON -----

    [Fact]
    public void Json_is_laid_out_with_indentation() =>
        Assert.Equal("{\n  \"kitchen\": 11550,\n  \"rooms\": [\n    \"hall\",\n    \"café\"\n  ]\n}",
            Layout(".json", "{\"kitchen\":11550,\"rooms\":[\"hall\",\"café\"]}"));

    [Fact]
    public void Numbers_keep_their_digits()
    {
        var laid = _formats.FormatForReading(".json", "[1.50,1e3,12345678901234567890]")!;

        Assert.Contains("1.50", laid);
        Assert.Contains("12345678901234567890", laid);
    }

    [Fact]
    public void Angle_brackets_and_quotes_are_not_escaped() =>
        Assert.Contains("\"<b>\"", _formats.FormatForReading(".json", "{\"a\":\"<b>\"}"));

    [Fact]
    public void Json_already_laid_out_is_left_as_it_is() =>
        Assert.Null(_formats.FormatForReading(".json", _formats.FormatForReading(".json", "[1]")!));

    [Theory]
    [InlineData("{ nope")]
    [InlineData("{ /* note */ \"a\": 1 }")]
    [InlineData("")]
    public void Json_that_is_not_json_is_left_as_it_is(string text) =>
        Assert.Null(_formats.FormatForReading(".json", text));

    [Fact]
    public void Other_formats_without_a_layout_are_left_as_they_are()
    {
        Assert.Null(_formats.FormatForReading(".csv", "a,b\n1,2"));
        Assert.Null(_formats.FormatForReading(".log", "{\"a\":1}"));
    }

    // ----- XML -----

    [Fact]
    public void Xml_gets_one_element_to_a_line() =>
        Assert.Equal("<a x=\"1\">\n  <b>t</b>\n  <c />\n</a>", Layout(".xml", "<a x=\"1\"><b>t</b><c/></a>"));

    [Fact]
    public void Xml_keeps_its_declaration_comments_cdata_and_entities() =>
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- note -->\n<a>\n  <b><![CDATA[1 < 2 & 3]]></b>\n  <c>x &amp; y &lt; z</c>\n</a>",
            Layout(".xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><!-- note --><a><b><![CDATA[1 < 2 & 3]]></b><c>x &amp; y &lt; z</c></a>"));

    [Theory]
    [InlineData("<p>Hello <b>big</b> world</p>")]
    [InlineData("<a><b></a>")]
    [InlineData("<!DOCTYPE a SYSTEM \"http://127.0.0.1:1/x.dtd\"><a><b/></a>")]
    [InlineData("")]
    public void Xml_that_would_change_or_cannot_be_read_is_left_as_it_is(string text) =>
        Assert.Null(_formats.FormatForReading(".xml", text));

    [Fact]
    public void Xml_already_laid_out_is_left_as_it_is() =>
        Assert.Null(_formats.FormatForReading(".xml", _formats.FormatForReading(".xml", "<a><b/></a>")!));

    // ----- YAML -----

    [Fact]
    public void Yaml_in_flow_style_becomes_block_style() =>
        Assert.Equal("a: 1\nb:\n  - 1\n  - 2\n  - c: d\n\"e f\": \"g\"",
            Layout(".yaml", "{a: 1, b: [1, 2, {c: d}], \"e f\": \"g\"}")!.TrimEnd());

    [Fact]
    public void Yaml_keeps_comments_anchors_and_multi_line_text() =>
        Assert.Equal("# top\nbase: &b\n  x: 1 # one\nuse:\n  <<: *b\n  text: |\n    line one\n    line two",
            Layout(".yml", "# top\nbase: &b {x: 1} # one\nuse:\n  <<: *b\n  text: |\n    line one\n    line two\n")!.TrimEnd());

    [Fact]
    public void Yaml_with_uneven_indentation_is_made_even() =>
        Assert.Equal("a:\n  b:\n    - 1\n    - 2", Layout(".yaml", "a:\n     b:\n      - 1\n      - 2\n")!.TrimEnd());

    [Fact]
    public void Two_yaml_documents_stay_two() =>
        Assert.Contains("---", Layout(".yaml", "a: {b: 1}\n---\nc: [2]\n"));

    [Theory]
    [InlineData("a:\n  b:\n    - 1\n    - 2\n")]
    [InlineData("a: [1\n")]
    [InlineData("")]
    public void Yaml_already_laid_out_or_not_yaml_is_left_as_it_is(string text) =>
        Assert.Null(_formats.FormatForReading(".yaml", text));

    // ----- CSV and TSV: reading -----

    static string Join(IReadOnlyList<IReadOnlyList<string>>? rows) =>
        rows is null ? "(none)" : string.Join(" / ", rows.Select(r => string.Join("|", r)));

    [Theory]
    [InlineData(".csv", "item,cost\ncabinets,8400\n", "item|cost / cabinets|8400")]
    [InlineData(".csv", "a,b\r\n1,2", "a|b / 1|2")]
    [InlineData(".csv", "name,note\n\"Smith, J\",\"says \"\"hi\"\"\"\n", "name|note / Smith, J|says \"hi\"")]
    [InlineData(".csv", "a,b\n\"x\ny\",z\n", "a|b / x\ny|z")]
    [InlineData(".csv", "a,b,c\n1,,3\n4\n", "a|b|c / 1||3 / 4")]
    [InlineData(".csv", "a;b\n1,5;2\n", "a|b / 1,5|2")]
    [InlineData(".tsv", "a\tb\n1\t2\n", "a|b / 1|2")]
    [InlineData(".csv", "", "")]
    [InlineData(".csv", "a\n\nb\n", "a /  / b")]
    public void A_table_is_read_into_cells(string extension, string text, string expected) =>
        Assert.Equal(expected, Join(_formats.ReadTable(extension, text)));

    [Fact]
    public void A_file_of_another_extension_is_not_read_as_a_table() =>
        Assert.Null(_formats.ReadTable(".json", "{}"));

    // ----- CSV and TSV: writing -----

    [Fact]
    public void Cells_are_written_with_commas_quotes_and_the_files_line_endings()
    {
        string[][] cells = [["name", "note"], ["Smith, J", "says \"hi\""], ["x", " pad"], ["", "line\nbreak"]];

        Assert.Equal("name,note\r\n\"Smith, J\",\"says \"\"hi\"\"\"\r\nx,\" pad\"\r\n,\"line\nbreak\"\r\n",
            _formats.WriteTable(".csv", cells, "a,b\r\n1,2\r\n"));
    }

    [Fact]
    public void No_final_break_is_added_when_the_file_had_none() =>
        Assert.Equal("a,b\n1,2", _formats.WriteTable(".csv", [["a", "b"], ["1", "2"]], "x,y\n3,4"));

    [Fact]
    public void Semicolons_and_tabs_stay_as_they_were()
    {
        Assert.Equal("a;b\n1,5;2\n", _formats.WriteTable(".csv", [["a", "b"], ["1,5", "2"]], "x;y\n"));
        Assert.Equal("a\tb\n", _formats.WriteTable(".tsv", [["a", "b"]], "x\ty\n"));
    }

    [Fact]
    public void What_is_written_reads_back_as_the_same_cells()
    {
        string[][] cells = [["name", "note"], ["Smith, J", "says \"hi\""], ["x", " pad"], ["", "line\nbreak"]];

        var text = _formats.WriteTable(".csv", cells, "a,b\n")!;

        Assert.Equal(Join(cells), Join(_formats.ReadTable(".csv", text)));
    }

    [Fact]
    public void A_file_read_and_written_unchanged_comes_back_the_same()
    {
        const string File = "a,b\n1,\"x,y\"\n";

        Assert.Equal(File, _formats.WriteTable(".csv", _formats.ReadTable(".csv", File)!, File));
    }

    [Fact]
    public void A_file_of_another_extension_is_not_written_as_a_table() =>
        Assert.Null(_formats.WriteTable(".json", [["a"]], "{}"));
}
