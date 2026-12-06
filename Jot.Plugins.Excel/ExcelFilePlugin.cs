using System.IO.Compression;
using System.Text;
using Jot.Plugins;

namespace Jot.Plugins.Excel;

/// <summary>
/// Excel in Jot, in two parts. It adds "Excel workbook" (.xlsx) to the new-file menu: a blank workbook with one empty
/// sheet, built here from its parts with <see cref="ZipArchive"/>. And it shows workbooks (.xlsx, .xlsm) as a web page
/// of their sheets, which it reads with ClosedXML. Jot reads and writes the user's files and gives the bytes; this
/// never touches them.
/// </summary>
public sealed class ExcelFilePlugin : IFileTypePlugin, IFileViewerPlugin
{
    private IJotHost? _host;

    public string Name => "Excel";

    /// <summary>Called once, though the class is two kinds of plugin.</summary>
    public ValueTask InitializeAsync(IJotHost host, CancellationToken ct)
    {
        _host = host;
        return ValueTask.CompletedTask;
    }

    public IReadOnlyList<string> Extensions { get; } = [".xlsx", ".xlsm"];

    public ValueTask<string> ViewAsync(ViewFileArgs e, CancellationToken ct) =>
        ValueTask.FromResult(WorkbookPage.Render(e.Content, e.FileName, message => _host?.Log.Warning(message)));

    public IReadOnlyList<NewFileType> FileTypes { get; } = [new("workbook", "Excel workbook", ".xlsx")];

    public ValueTask<byte[]> CreateFileAsync(CreateFileArgs e, CancellationToken ct) =>
        ValueTask.FromResult(BlankWorkbook());

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The smallest workbook Excel opens without complaint: one sheet called "Sheet1", nothing in it.</summary>
    internal static byte[] BlankWorkbook()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            // The content types part goes first, which is where readers look for it.
            Add(zip, "[Content_Types].xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
                </Types>
                """);

            Add(zip, "_rels/.rels", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="{PackageRelationships}">
                <Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);

            Add(zip, "xl/workbook.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <workbook xmlns="{Main}" xmlns:r="{Relationships}">
                <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);

            Add(zip, "xl/_rels/workbook.xml.rels", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="{PackageRelationships}">
                <Relationship Id="rId1" Type="{Relationships}/worksheet" Target="worksheets/sheet1.xml"/>
                <Relationship Id="rId2" Type="{Relationships}/styles" Target="styles.xml"/>
                </Relationships>
                """);

            Add(zip, "xl/worksheets/sheet1.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <worksheet xmlns="{Main}"><sheetData/></worksheet>
                """);

            // One of everything the cells can point at. Excel opens a workbook without this, but other readers are fussier.
            Add(zip, "xl/styles.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <styleSheet xmlns="{Main}">
                <fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
                <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
                <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
                <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
                <cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs>
                <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
                </styleSheet>
                """);
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive zip, string name, string xml)
    {
        // Raw string literals are indented in the source; the XML itself starts at the left, with no byte-order mark.
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(xml.Replace("\r\n", "\n").Trim() + "\n");
    }
}
