namespace Jot.Tests;

public class MovedLinksTests
{
    // Links when files and folders move.
    [Fact]
    public void Links_when_files_and_folders_move()
    {
        {
            var linked = Path.Combine(Path.GetTempPath(), "jot-tests-" + Guid.NewGuid().ToString("N"));
            var content = new ProjectContentService();
            string Full(string relative) => Path.Combine(linked, relative);
            void Put(string relative, string text)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Full(relative))!);
                File.WriteAllText(Full(relative), text);
            }

            string Get(string relative) => File.ReadAllText(Full(relative));

            try
            {
                Put("kitchen/cabinets.md", "# Cabinet layout\n\n[plan](plan.pdf) ![](cabinets.assets/a.png) [out](../index.md)\n[[Cabinet layout]] [[Index]]\n");
                Put("kitchen/plan.pdf", "pdf");
                Put("kitchen/cabinets.assets/a.png", "png");
                Put("kitchen/folder.json", "{\"Name\":\"Kitchen\"}");
                Put("index.md", "# Index\n\n[c](kitchen/cabinets.md#top) [[Kitchen/Cabinet layout|here]] [[kitchen/cabinets]] [[Cabinet layout]]\n"
                    + "[web](https://example.com/kitchen/x) `[c](kitchen/cabinets.md)` [gone](kitchen/nothing.md)\n\n```\n[[kitchen/cabinets]]\n```\n[ref]: kitchen/plan.pdf\n");

                var result = content.RenameFolder(linked, "kitchen", "The Galley");
                Equal("renaming a folder says the links were changed", "Updated the links in 1 note.", result.Reason);
                Equal("links into a renamed folder follow it", "# Index\n\n[c](the-galley/cabinets.md#top) [[The Galley/Cabinet layout|here]] [[the-galley/cabinets]] [[Cabinet layout]]\n"
                    + "[web](https://example.com/kitchen/x) `[c](kitchen/cabinets.md)` [gone](kitchen/nothing.md)\n\n```\n[[kitchen/cabinets]]\n```\n[ref]: the-galley/plan.pdf\n", Get("index.md"));
                Equal("links within it are left alone", true, Get("the-galley/cabinets.md").Contains("[plan](plan.pdf) ![](cabinets.assets/a.png) [out](../index.md)"));

                Directory.CreateDirectory(Full("house/ground floor"));
                result = content.Move(linked, "the-galley", Path.Combine("house", "ground floor"));
                Equal("moving a folder updates links both ways", "Updated the links in 2 notes.", result.Reason);
                Equal("into it, with spaces escaped", true, Get("index.md").Contains("[c](house/ground%20floor/the-galley/cabinets.md#top)"));
                Equal("out of it", true, Get("house/ground floor/the-galley/cabinets.md").Contains("[out](../../../index.md)"));

                result = content.Move(linked, Path.Combine("house", "ground floor", "the-galley", "cabinets.md"), "");
                var cabinets = Get("cabinets.md");
                Equal("a moved note's links to what stayed", true, cabinets.Contains("[plan](house/ground%20floor/the-galley/plan.pdf)") && cabinets.Contains("[out](index.md)"));
                Equal("its pictures go with it, so those links stand", true, cabinets.Contains("![](cabinets.assets/a.png)"));
                Equal("a wiki link loses folders that are wrong", true, Get("index.md").Contains("[[Cabinet layout|here]] [[cabinets]]"));

                Put("notes/todo.md", "# Todo\n");
                Put("shed/todo.md", "# Todo\n");
                Put("shed/list.md", "# List\n\n[[Todo]]\n");
                content.Move(linked, Path.Combine("shed", "list.md"), "notes");
                Equal("a wiki link keeps its note when another of the name is now nearer", "# List\n\n[[shed/Todo]]\n", Get("notes/list.md").Replace("\r\n", "\n"));

                Equal("a move that breaks nothing says nothing", null, content.Move(linked, Path.Combine("notes", "todo.md"), "house").Reason);
            }
            finally
            {
                Directory.Delete(linked, recursive: true);
            }
        }
    }
}
