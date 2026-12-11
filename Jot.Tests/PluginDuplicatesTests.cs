namespace Jot.Tests;

public class PluginDuplicatesTests
{
    // The same plugin in a place and again below it: the copy that reaches furthest is used.
    [Fact]
    public void The_copy_that_reaches_furthest_is_used()
    {
        {
            // Real plugins, taken from what this test program was built with.
            void CopyPlugin(string name, string intoPlace)
            {
                var target = Path.Combine(intoPlace, "plugins", name);
                Directory.CreateDirectory(target);
                foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, name + ".*").Concat(Directory.GetFiles(AppContext.BaseDirectory, "YamlDotNet.dll")).Concat(Directory.GetFiles(AppContext.BaseDirectory, "HtmlAgilityPack.dll")))
                    File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            }

            string MakeProject(string root, string name)
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                File.WriteAllText(Path.Combine(folder, "project.json"), "{\"Name\":\"" + name + "\"}");
                return folder;
            }

            // Runs discovery and loading on a notes folder, and says what each plugin came to. Nothing is allowed, so no plugin is
            // run (a plugin that was loaded would keep its files open until the program ends); a copy that isn't used is told so first.
            (PluginCatalog Catalog, string Summary) Look(string root)
            {
                var lookConfig = new TestConfig(root);
                var lookSettings = new SettingsService(lookConfig);
                lookSettings.SetNotesRoot(root);
                var lookCatalog = new PluginCatalog(lookConfig, lookSettings, new NoPluginUi(), new PluginLog(new LogFolder(lookConfig, lookSettings)), new NoApprovals());
                lookCatalog.Discover();
                lookCatalog.Load([]);
                string Where(PluginInfo x) => Path.GetRelativePath(root, x.Place.Path).Replace('\\', '/');
                return (lookCatalog, string.Join("; ", lookCatalog.Plugins.Select(x => $"{x.FolderName}@{Where(x)}={x.Status}")));
            }

            const string Text = "Jot.Plugins.CommonTextFormats";
            const string Web = "Jot.Plugins.Html";

            // The notes folder, a project, and a folder in the project all have it.
            var dupRoot = Directory.CreateTempSubdirectory("jot-plugin-dups-").FullName;
            try
            {
                var alpha = MakeProject(dupRoot, "alpha");
                var docs = Directory.CreateDirectory(Path.Combine(alpha, "docs")).FullName;
                var beta = MakeProject(dupRoot, "beta");
                CopyPlugin(Text, dupRoot);
                CopyPlugin(Text, alpha);
                CopyPlugin(Text, docs);
                CopyPlugin(Text, beta);

                var (catalog3, summary3) = Look(dupRoot);
                Equal("the notes folder's copy is used, and the ones below it are not",
                    $"{Text}@.=NotAllowed; {Text}@alpha=NotUsed; {Text}@alpha/docs=NotUsed; {Text}@beta=NotUsed", summary3);
                Equal("each unused copy is reported with the one used", $"{dupRoot}|{dupRoot}|{dupRoot}",
                    string.Join("|", catalog3.Duplicates.Select(x => x.Kept.Place.Path)));
                Equal("and nobody is asked about them", 1, catalog3.Discover().Count);
                Equal("the one asked about is the notes folder's", dupRoot, catalog3.Discover().Single().Place.Path);
                Equal("an unused copy says why", true, catalog3.Plugins.First(x => x.Status == PluginStatus.NotUsed).Error!.Contains("Notes folder"));
            }
            finally
            {
                Directory.Delete(dupRoot, recursive: true);
            }

            // A project and a folder in it: the project's copy is used. Another project's copy is its own.
            dupRoot = Directory.CreateTempSubdirectory("jot-plugin-dups-").FullName;
            try
            {
                var alpha = MakeProject(dupRoot, "alpha");
                var docs = Directory.CreateDirectory(Path.Combine(alpha, "docs")).FullName;
                var beta = MakeProject(dupRoot, "beta");
                CopyPlugin(Web, alpha);
                CopyPlugin(Web, docs);
                CopyPlugin(Web, beta);

                var (catalog2, summary2) = Look(dupRoot);
                Equal("a project's copy is used over its folder's, and another project's is its own",
                    $"{Web}@alpha=NotAllowed; {Web}@alpha/docs=NotUsed; {Web}@beta=NotAllowed", summary2);
                Equal("one is not used, and it says which is", "alpha", Path.GetFileName(catalog2.Duplicates.Single().Kept.Place.Path));
                Equal("the notice names the plugin and the places", true,
                    catalog2.Duplicates.Single().Explain(dupRoot).Contains("Project: alpha"));
            }
            finally
            {
                Directory.Delete(dupRoot, recursive: true);
            }

            // Different plugins in different places have nothing to do with each other.
            dupRoot = Directory.CreateTempSubdirectory("jot-plugin-dups-").FullName;
            try
            {
                var alpha = MakeProject(dupRoot, "alpha");
                var docs = Directory.CreateDirectory(Path.Combine(alpha, "docs")).FullName;
                CopyPlugin(Text, alpha);
                CopyPlugin(Web, docs);

                var (catalog1, summary1) = Look(dupRoot);
                Equal("two different plugins are each their own", $"{Text}@alpha=NotAllowed; {Web}@alpha/docs=NotAllowed", summary1);
                Equal("with nothing to report", 0, catalog1.Duplicates.Count);
            }
            finally
            {
                Directory.Delete(dupRoot, recursive: true);
            }
        }
    }
}
