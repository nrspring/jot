using System.Text;
using System.Xml;
using System.Xml.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Jot.Plugins.CommonTextFormats;

/// <summary>
/// Lays XML and YAML out for reading: one indent per level, one element or entry to a line. Each gives back null for text
/// that can't be read as that format, or is laid out already, which is then shown as it is.
/// </summary>
internal static class Layouts
{
    /// <summary>XML with each element on its own line, indented. Comments, CDATA and the declaration stay. A document with a DTD is shown as it is.</summary>
    public static string? Xml(string text)
    {
        try
        {
            // Nothing is fetched and no DTD is read: the file is only being laid out.
            var read = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true };
            using var reader = XmlReader.Create(new StringReader(text), read);
            var document = XDocument.Load(reader, LoadOptions.None);

            var write = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\n",
                NewLineHandling = NewLineHandling.Replace,
                Encoding = new UTF8Encoding(false),
                // The declaration is the file's own, written below: the writer would change "UTF-8" to "utf-8".
                OmitXmlDeclaration = true,
            };

            using var stream = new MemoryStream();
            using (var writer = XmlWriter.Create(stream, write))
                document.Save(writer);

            var body = Encoding.UTF8.GetString(stream.ToArray());
            return Different(text, document.Declaration is { } declaration ? declaration + "\n" + body : body);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// YAML with every collection in block style, two spaces to a level. Comments, anchors, tags, quoting and multi-line
    /// text stay as they are; a blank line between entries does not. It is only read, never saved, so it needs no care
    /// beyond showing what the file says.
    /// </summary>
    public static string? Yaml(string text)
    {
        try
        {
            var parser = new Parser(new Scanner(new StringReader(text), skipComments: false));
            var output = new StringWriter { NewLine = "\n" };
            var emitter = new Emitter(output, EmitterSettings.Default.WithBestIndent(2).WithBestWidth(int.MaxValue).WithIndentedSequences());

            while (parser.MoveNext())
            {
                ParsingEvent next = parser.Current!;
                next = next switch
                {
                    MappingStart m => new MappingStart(m.Anchor, m.Tag, m.IsImplicit, MappingStyle.Block),
                    SequenceStart s => new SequenceStart(s.Anchor, s.Tag, s.IsImplicit, SequenceStyle.Block),
                    _ => next
                };

                emitter.Emit(next);
            }

            return Different(text, output.ToString());
        }
        catch (YamlException)
        {
            return null;
        }
    }

    /// <summary>The laid out text, or null if it is what the file already has (apart from line endings and the end of the text).</summary>
    private static string? Different(string original, string laidOut) =>
        Normal(laidOut) == Normal(original) ? null : laidOut;

    private static string Normal(string text) => text.Replace("\r\n", "\n").TrimEnd();
}
