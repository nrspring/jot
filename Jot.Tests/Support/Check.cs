using System.Runtime.CompilerServices;
using Jot.Services.Export;
using Jot.Services.Notes;
using Xunit.Sdk;

namespace Jot.Tests;

/// <summary>Helpers the tests share. <see cref="Equal"/> names what is being checked, so a failure says which check it was.</summary>
public static class Check
{
    [ModuleInitializer]
    public static void UseEnglish()
    {
        // The tests read numbers and dates as written in English, whatever the machine they run on is set to.
        var english = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = english;
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentCulture = english;
        CultureInfo.CurrentUICulture = english;
    }

    public static void Equal(string what, object? expected, object? actual)
    {
        if (Equals(expected, actual))
            return;

        throw new XunitException($"{what}\n  expected: {Show(expected)}\n  actual:   {Show(actual)}");
    }

    static string Show(object? value) => value is null ? "(null)" : value.ToString()!.Replace("\n", "⏎");

    public static string[] Lines(string text) => text.Split('\n');

    public static MarkdownTable Read(string text) => MarkdownTable.Find(Lines(text), 0)!.Table;

    public static string Write(MarkdownTable table) => string.Join('\n', table.Write());

    public static string Cells(MarkdownTable table) =>
        string.Join(';', Enumerable.Range(0, table.RowCount).Select(r => string.Join(',', Enumerable.Range(0, table.ColumnCount).Select(c => table[r, c]))));

    public static string Copied(string text) =>
        MarkdownTable.ParseCopiedCells(text) is { } rows ? string.Join(';', rows.Select(r => string.Join(',', r))) : "(text)";

    /// <summary>A note as the page that is exported from it, without the blank lines around it.</summary>
    public static string Page(string markdown) => NoteHtml.Body(markdown, "", "").Trim();

    /// <summary>A folder of its own that is taken away again when disposed.</summary>
    public sealed class TempFolder : IDisposable
    {
        public TempFolder(string prefix = "jot-tests-") => Path = Directory.CreateTempSubdirectory(prefix).FullName;

        public string Path { get; }

        public string Full(string relative) => System.IO.Path.Combine(Path, relative);

        public string Put(string relative, string text = "x")
        {
            var full = Full(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
            return full;
        }

        public string PutBytes(string relative, byte[] bytes)
        {
            var full = Full(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
            return full;
        }

        public string Get(string relative) => File.ReadAllText(Full(relative));

        public bool Has(string relative) => File.Exists(Full(relative)) || Directory.Exists(Full(relative));

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public override string ToString() => Path;
    }
}
