using System.IO.Compression;
using System.Runtime.CompilerServices;
using ClosedXML.Excel;
using Jot.Plugins.Excel;

namespace Jot.Plugins.Excel.Tests;

public class ExcelFilePluginTests
{
    // Cells are shown as Excel would show them, which follows the culture; the checks below expect English.
    [ModuleInitializer]
    internal static void English()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    sealed class Log : IPluginLogger
    {
        public List<string> Warnings { get; } = [];
        public void Info(string message) { }
        public void Warning(string message) => Warnings.Add(message);
        public void Error(string message, Exception? exception = null) { }
    }

    sealed class Host(IPluginLogger log) : IJotHost
    {
        public string NotesRoot => "";
        public string DataFolder => "";
        public string PluginFolder => "";
        public PluginScope Scope => PluginScope.Root;
        public string ScopePath => "";
        public IPluginLogger Log => log;
        public Version JotVersion => new(1, 0);
        public void Notify(string message) { }
        public void RefreshProject() { }
        public void RefreshFolder(string fullPath) { }
    }

    readonly ExcelFilePlugin _plugin = new();

    static byte[] Workbook(Action<XLWorkbook> build)
    {
        using var workbook = new XLWorkbook();
        build(workbook);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    string View(byte[] content, string name = "book.xlsx") =>
        _plugin.ViewAsync(new ViewFileArgs(".xlsx", name, content, "Home", "C:\\Home", ""), TestContext.Current.CancellationToken).AsTask().Result;

    byte[] Blank() =>
        _plugin.CreateFileAsync(new CreateFileArgs("workbook", "Budget", "Home", "C:\\Home", ""), TestContext.Current.CancellationToken).AsTask().Result;

    // ----- What the plugin says about itself -----

    [Fact]
    public void It_has_a_name_and_shows_xlsx_and_xlsm_files()
    {
        Assert.Equal("Excel", _plugin.Name);
        Assert.Equal([".xlsx", ".xlsm"], _plugin.Extensions);
    }

    [Fact]
    public void It_offers_one_new_file_type_the_excel_workbook() =>
        Assert.Equal([new NewFileType("workbook", "Excel workbook", ".xlsx")], _plugin.FileTypes);

    // ----- Making a workbook -----

    [Fact]
    public void A_new_workbook_is_a_zip_with_the_parts_a_workbook_needs()
    {
        var bytes = Blank();

        using var zip = new ZipArchive(new MemoryStream(bytes));
        var names = zip.Entries.Select(x => x.FullName).ToList();
        Assert.Equal("[Content_Types].xml", names[0]);
        Assert.Contains("_rels/.rels", names);
        Assert.Contains("xl/workbook.xml", names);
        Assert.Contains("xl/_rels/workbook.xml.rels", names);
        Assert.Contains("xl/worksheets/sheet1.xml", names);
        Assert.Contains("xl/styles.xml", names);
    }

    [Fact]
    public void Every_part_of_a_new_workbook_is_well_formed_xml_without_a_byte_order_mark()
    {
        using var zip = new ZipArchive(new MemoryStream(Blank()));

        foreach (var entry in zip.Entries)
        {
            using var reader = entry.Open();
            var text = new StreamReader(reader).ReadToEnd();
            Assert.False(text.StartsWith('\uFEFF'), entry.FullName);
            System.Xml.Linq.XDocument.Parse(text);
        }
    }

    [Fact]
    public void A_new_workbook_opens_with_one_empty_sheet_called_Sheet1()
    {
        using var workbook = new XLWorkbook(new MemoryStream(Blank()));

        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal("Sheet1", sheet.Name);
        Assert.Null(sheet.LastCellUsed());
    }

    [Fact]
    public void Two_new_workbooks_are_the_same()
    {
        Assert.Equal(Blank(), Blank());
    }

    [Fact]
    public void A_new_workbook_is_shown_as_an_empty_sheet()
    {
        var page = View(Blank());

        Assert.Contains("This sheet is empty.", page);
        Assert.DoesNotContain("<table", page);
    }

    // ----- Showing a workbook -----

    [Fact]
    public void A_page_is_a_whole_document_titled_with_the_file_name_encoded()
    {
        var page = View(Workbook(w => w.AddWorksheet("S").Cell("A1").Value = "x"), "Q&A <1>.xlsx");

        Assert.StartsWith("<!DOCTYPE html>", page);
        Assert.Contains("<title>Q&amp;A &lt;1&gt;.xlsx</title>", page);
        Assert.EndsWith("</html>\n", page);
    }

    [Fact]
    public void Cells_come_out_in_rows_with_column_letters_and_row_numbers()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("Costs");
            s.Cell("A1").Value = "item";
            s.Cell("B1").Value = "cost";
            s.Cell("A2").Value = "cabinets";
            s.Cell("B2").Value = 8400;
        }));

        Assert.Contains("<th>A</th><th>B</th>", page);
        // A heading over numbers, and a tie, count as numbers, so the whole column lines up on the right.
        Assert.Contains("<tr><th>1</th><td>item</td><td class=\"r\">cost</td></tr>", page);
        Assert.Contains("<tr><th>2</th><td>cabinets</td><td class=\"r\">8400</td></tr>", page);
    }

    [Fact]
    public void Numbers_are_shown_as_excel_would_and_text_is_encoded()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("S");
            s.Cell("A1").Value = 0.125;
            s.Cell("A1").Style.NumberFormat.Format = "0.0%";
            s.Cell("A2").Value = 1234.5;
            s.Cell("A2").Style.NumberFormat.Format = "#,##0.00";
            s.Cell("B1").Value = "a < b & <script>";
        }));

        Assert.Contains(">12.5%<", page);
        Assert.Contains(">1,234.50<", page);
        Assert.Contains("a &lt; b &amp; &lt;script&gt;", page);
        Assert.DoesNotContain("<script>", page);
    }

    [Fact]
    public void A_column_of_numbers_is_right_aligned_and_a_column_of_words_is_not()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("S");
            s.Cell("A1").Value = "word";
            s.Cell("B1").Value = 7;
        }));

        Assert.Contains("<td>word</td>", page);
        Assert.Contains("<td class=\"r\">7</td>", page);
    }

    [Fact]
    public void A_sheet_with_empty_rows_between_keeps_the_row_numbers_of_the_workbook()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("S");
            s.Cell("A1").Value = "top";
            s.Cell("A4").Value = "bottom";
        }));

        Assert.Contains("<tr><th>2</th><td></td></tr>", page);
        Assert.Contains("<tr><th>4</th><td>bottom</td></tr>", page);
    }

    [Fact]
    public void Hidden_rows_and_columns_are_left_out()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("S");
            s.Cell("A1").Value = "shown";
            s.Cell("B1").Value = "hidden column";
            s.Cell("A2").Value = "hidden row";
            s.Column(2).Hide();
            s.Row(2).Hide();
        }));

        Assert.Contains("shown", page);
        Assert.DoesNotContain("hidden column", page);
        Assert.DoesNotContain("hidden row", page);
        Assert.DoesNotContain("<th>B</th>", page);
    }

    [Fact]
    public void Nothing_is_run_or_loaded_by_the_page()
    {
        var page = View(Workbook(w => w.AddWorksheet("S").Cell("A1").Value = "=HYPERLINK(\"https://evil.example\")"));

        Assert.DoesNotContain("<script", page);
        Assert.DoesNotContain("<img", page);
        Assert.DoesNotContain("<a href=\"http", page);
    }

    // ----- Sheets -----

    [Fact]
    public void One_sheet_has_no_tabs()
    {
        var page = View(Workbook(w => w.AddWorksheet("Only").Cell("A1").Value = "x"));

        Assert.DoesNotContain("<nav>", page);
        Assert.Contains("<section id=\"s1\">", page);
    }

    [Fact]
    public void Several_sheets_each_get_a_tab_and_a_section_in_order_with_their_names_encoded()
    {
        var page = View(Workbook(w =>
        {
            w.AddWorksheet("Costs").Cell("A1").Value = "c";
            w.AddWorksheet("Q&A").Cell("A1").Value = "q";
            w.AddWorksheet("Last").Cell("A1").Value = "l";
        }));

        Assert.Contains("<nav><a href=\"#s1\">Costs</a><a href=\"#s2\">Q&amp;A</a><a href=\"#s3\">Last</a></nav>", page);
        Assert.True(page.IndexOf("id=\"s1\"") < page.IndexOf("id=\"s2\""));
        Assert.True(page.IndexOf("id=\"s2\"") < page.IndexOf("id=\"s3\""));
    }

    [Fact]
    public void A_hidden_sheet_is_left_out()
    {
        var page = View(Workbook(w =>
        {
            w.AddWorksheet("Visible").Cell("A1").Value = "yes";
            w.AddWorksheet("Secret").Cell("A1").Value = "no";
            w.Worksheet("Secret").Visibility = XLWorksheetVisibility.Hidden;
        }));

        Assert.Contains("yes", page);
        Assert.DoesNotContain("Secret", page);
        Assert.DoesNotContain("<nav>", page);
    }

    [Fact]
    public void An_empty_sheet_beside_a_full_one_says_so()
    {
        var page = View(Workbook(w =>
        {
            w.AddWorksheet("Full").Cell("A1").Value = "x";
            w.AddWorksheet("Empty");
        }));

        Assert.Contains("This sheet is empty.", page);
    }

    // ----- Too big, or not a workbook -----

    [Fact]
    public void A_sheet_wider_than_a_hundred_columns_is_cut_and_says_so()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("Wide");
            s.Cell(1, 1).Value = "first";
            s.Cell(1, 101).Value = "beyond";
        }));

        Assert.Contains("First 5,000 rows and 100 columns only.", page);
        Assert.DoesNotContain("beyond", page);
        Assert.Contains("<th>CV</th>", page);
        Assert.DoesNotContain("<th>CW</th>", page);
    }

    [Fact]
    public void A_sheet_longer_than_five_thousand_rows_is_cut_and_says_so()
    {
        var page = View(Workbook(w =>
        {
            var s = w.AddWorksheet("Long");
            s.Cell(1, 1).Value = "first";
            s.Cell(5001, 1).Value = "beyond";
        }));

        Assert.Contains("First 5,000 rows and 100 columns only.", page);
        Assert.DoesNotContain("beyond", page);
        Assert.Contains("<tr><th>5000</th>", page);
        Assert.DoesNotContain("<tr><th>5001</th>", page);
    }

    [Fact]
    public void A_sheet_that_fits_says_only_that_it_shows_values()
    {
        var page = View(Workbook(w => w.AddWorksheet("S").Cell("A1").Value = "x"));

        Assert.Contains("Values only: no colours, charts or pictures.", page);
        Assert.DoesNotContain("First 5,000", page);
    }

    [Theory]
    [InlineData("")]
    [InlineData("this is not a workbook")]
    public void A_file_that_is_not_a_workbook_gets_a_page_saying_so_and_does_not_throw(string text)
    {
        var page = View(System.Text.Encoding.UTF8.GetBytes(text));

        Assert.Contains("open this workbook.", page);
        Assert.DoesNotContain("<table", page);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_put_in_the_log_with_its_name_once_the_plugin_is_started()
    {
        var log = new Log();
        await _plugin.InitializeAsync(new Host(log), TestContext.Current.CancellationToken);

        View([1, 2, 3], "broken.xlsx");

        var warning = Assert.Single(log.Warnings);
        Assert.Contains("\"broken.xlsx\"", warning);
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_fine_before_the_plugin_is_started()
    {
        var page = View([1, 2, 3]);

        Assert.Contains("open this workbook.", page);
    }

    [Fact]
    public async Task A_good_file_puts_nothing_in_the_log()
    {
        var log = new Log();
        await _plugin.InitializeAsync(new Host(log), TestContext.Current.CancellationToken);

        View(Blank());

        Assert.Empty(log.Warnings);
    }
}
