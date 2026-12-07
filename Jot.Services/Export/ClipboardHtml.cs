using System.Text;

namespace Jot.Services.Export;

/// <summary>
/// A page as Windows wants HTML on the clipboard (its "HTML Format"), so that pasting into mail or a word processor gives
/// formatted text: UTF-8, behind a short header saying at which byte the page and the part to be pasted start and end.
/// </summary>
public static class ClipboardHtml
{
    private const string Start = "<!--StartFragment-->";
    private const string End = "<!--EndFragment-->";

    /// <param name="page">A whole page, as <see cref="NoteHtml.Page"/> makes it. What is inside its "main" is pasted.</param>
    public static byte[] ForWindows(string page)
    {
        var open = page.IndexOf("<main>", StringComparison.Ordinal) + "<main>".Length;
        var close = page.LastIndexOf("</main>", StringComparison.Ordinal);
        var marked = page[..open] + Start + page[open..close] + End + page[close..];

        // The numbers are always ten digits, so the header is the same length whatever they are.
        static string Header(int startHtml, int endHtml, int startFragment, int endFragment) =>
            $"Version:0.9\r\nStartHTML:{startHtml:D10}\r\nEndHTML:{endHtml:D10}\r\nStartFragment:{startFragment:D10}\r\nEndFragment:{endFragment:D10}\r\n";

        var header = Header(0, 0, 0, 0).Length;
        var from = marked.IndexOf(Start, StringComparison.Ordinal) + Start.Length;
        var to = marked.LastIndexOf(End, StringComparison.Ordinal);
        int Bytes(int characters) => header + Encoding.UTF8.GetByteCount(marked.AsSpan(0, characters));

        return Encoding.UTF8.GetBytes(Header(header, Bytes(marked.Length), Bytes(from), Bytes(to)) + marked);
    }
}
