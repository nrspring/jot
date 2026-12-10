using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Jot.Plugins;
using Jot.Services.Plugins.Interfaces;
using Jot.Services.Plugins.Models;

namespace Jot.Services.Plugins.Implementations;

/// <summary>What <see cref="PluginLoader"/> found: every plugin folder, and the plugins that can be called.</summary>
internal sealed record PluginLoadResult(IReadOnlyList<PluginInfo> All, IReadOnlyList<LoadedPlugin> Active);

/// <summary>
/// Makes the plugins in the <c>plugins</c> folder of each place it is given. Each plugin is <c>plugins\Name\Name.dll</c>;
/// other DLLs in the folder are its dependencies and are never looked at for plugins. A plugin that goes wrong is recorded with its reason and
/// skipped, and never stops the others.
/// </summary>
internal static class PluginLoader
{
    public const string ContractAssemblyName = "Jot.Plugins";

    /// <summary>The oldest contract version (its major number) that this Jot still supports.</summary>
    public const int OldestSupportedContractMajor = 2;

    /// <summary>Members of <see cref="IJotPlugin"/> that aren't hooks, so aren't listed as overridden.</summary>
    private static readonly string[] NotHooks = [nameof(IJotPlugin.InitializeAsync)];

    /// <summary>
    /// Every plugin folder of every place, in the order they are called: the places in the order given, and within a
    /// place the folders in alphabetical order. A place with no plugins folder has none. Nothing is opened but folders.
    /// </summary>
    public static List<(string Folder, PluginPlace Place)> ListFolders(IEnumerable<PluginPlace> places)
    {
        var found = new List<(string, PluginPlace)>();
        foreach (var place in places)
        {
            try
            {
                if (!Directory.Exists(place.PluginsFolder))
                    continue;

                foreach (var folder in Directory.EnumerateDirectories(place.PluginsFolder).OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
                {
                    if (!Path.GetFileName(folder).StartsWith('.'))
                        found.Add((folder, place));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A place that can't be read has no plugins this time.
            }
        }

        return found;
    }

    /// <summary>
    /// Looks at a plugin folder without running any of it: reads the DLL's metadata and takes the fingerprint of the
    /// folder. Null for a folder Jot turns away on its own (no DLL, not a .NET assembly, a contract version it doesn't
    /// support, or a DLL it can't read), which <see cref="LoadAll"/> lists as failed or refused and nobody is asked about.
    /// </summary>
    public static PluginCandidate? Discover(string folder, PluginPlace place, IPluginApprovals approvals)
    {
        try
        {
            var dllPath = Path.Combine(folder, Path.GetFileName(folder) + ".dll");
            if (!File.Exists(dllPath))
                return null;

            var inspected = Inspect(dllPath);
            if (inspected.Problem is not null)
                return null;

            var contents = PluginFingerprint.Measure(folder);
            return new PluginCandidate(
                folder, place, inspected.Version, contents?.Fingerprint,
                approvals.StateOf(folder, contents?.Fingerprint), contents?.FileCount ?? 0, contents?.TotalBytes ?? 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Loads the plugins in the folders given, in that order. A folder <paramref name="whyNot"/> has a reason for is listed
    /// as <see cref="PluginStatus.NotAllowed"/> with that reason and none of it is run, but only once it has passed the
    /// checks that turn a folder away without running anything.
    /// </summary>
    /// <param name="whyNot">Null for a folder that may be loaded; otherwise why it may not, worded for the user.</param>
    /// <param name="notUsed">Null for a folder that is its own plugin; otherwise why another copy is used instead of it, worded for the user. Asked first, so nothing of it is run or allowed.</param>
    public static PluginLoadResult LoadAll(IEnumerable<(string Folder, PluginPlace Place)> folders, Func<string, string?> whyNot, Func<string, string?>? notUsed = null)
    {
        var all = new List<PluginInfo>();
        var active = new List<LoadedPlugin>();

        foreach (var (folder, place) in folders)
        {
            // Gone since it was found, because the user removed it when asked: nothing to list.
            if (!Directory.Exists(folder))
                continue;

            try
            {
                LoadFolder(folder, place, whyNot, notUsed, all, active);
            }
            catch (Exception ex)
            {
                // Anything not expected still must not stop Jot or the plugins after this one.
                all.Add(Failed(folder, place, null, Describe(ex)));
            }
        }

        return new PluginLoadResult(all, active);
    }

    private static void LoadFolder(string folder, PluginPlace place, Func<string, string?> whyNot, Func<string, string?>? notUsed, List<PluginInfo> all, List<LoadedPlugin> active)
    {
        var folderName = Path.GetFileName(folder);
        var dllPath = Path.Combine(folder, folderName + ".dll");
        if (!File.Exists(dllPath))
        {
            all.Add(Failed(folder, place, null, $"There is no {folderName}.dll in the folder. The DLL must be named after its folder."));
            return;
        }

        var inspected = Inspect(dllPath);
        if (inspected.Problem is { } problem)
        {
            all.Add(new PluginInfo(folder, folderName, inspected.Version, problem.Status, problem.Reason, [], [], place));
            return;
        }

        // The copy in the place above is the one used, whether or not this one would have been allowed.
        if (notUsed?.Invoke(folder) is { } instead)
        {
            all.Add(new PluginInfo(folder, folderName, inspected.Version, PluginStatus.NotUsed, instead, [], [], place));
            return;
        }

        // Past this point code runs: the load context reads the DLL and the constructor is called.
        if (whyNot(folder) is { } reason)
        {
            all.Add(new PluginInfo(folder, folderName, inspected.Version, PluginStatus.NotAllowed, reason, [], [], place));
            return;
        }

        Assembly assembly;
        Type[] types;
        try
        {
            assembly = new PluginLoadContext(dllPath).LoadFromAssemblyPath(dllPath);
            types = assembly.GetExportedTypes()
                .Where(x => x is { IsClass: true, IsAbstract: false } && IsPlugin(x))
                .ToArray();
        }
        catch (Exception ex)
        {
            all.Add(Failed(folder, place, inspected.Version, Describe(ex)));
            return;
        }

        if (types.Length == 0)
        {
            all.Add(Failed(folder, place, inspected.Version, "The DLL has no public class that implements IJotPlugin, IFileTypePlugin, IFileViewerPlugin or ITextFormatPlugin."));
            return;
        }

        foreach (var type in types)
            all.Add(MakePlugin(type, folder, place, inspected.Version, active));
    }

    private static PluginInfo MakePlugin(Type type, string folder, PluginPlace place, Version? version, List<LoadedPlugin> active)
    {
        if (type.GetConstructor(Type.EmptyTypes) is null)
            return Failed(folder, place, version, $"{type.Name} has no public constructor without parameters.", type.Name);

        object instance;
        string name;
        try
        {
            instance = Activator.CreateInstance(type)!;
            name = (instance as IJotPlugin)?.Name ?? (instance as IFileTypePlugin)?.Name ?? (instance as IFileViewerPlugin)?.Name ?? ((ITextFormatPlugin)instance).Name;
        }
        catch (Exception ex)
        {
            return Failed(folder, place, version, Describe(ex), type.Name);
        }

        if (string.IsNullOrWhiteSpace(name))
            name = type.Name;

        var info = new PluginInfo(folder, name.Trim(), version, PluginStatus.Loaded, null, FindOverriddenHooks(type), [], place)
        {
            IsFileTypePlugin = typeof(IFileTypePlugin).IsAssignableFrom(type),
            IsFileViewerPlugin = typeof(IFileViewerPlugin).IsAssignableFrom(type),
            IsTextFormatPlugin = typeof(ITextFormatPlugin).IsAssignableFrom(type),
        };
        active.Add(new LoadedPlugin(instance, type.FullName ?? type.Name, info));
        return info;
    }

    /// <summary>
    /// The hooks the plugin's class gives its own body, as opposed to the empty one on <see cref="IJotPlugin"/>.
    /// A hook inherited from a base class counts.
    /// </summary>
    internal static IReadOnlyList<string> FindOverriddenHooks(Type pluginType)
    {
        // A class that only offers file types has no hooks.
        if (!typeof(IJotPlugin).IsAssignableFrom(pluginType))
            return [];

        var map = pluginType.GetInterfaceMap(typeof(IJotPlugin));
        var hooks = new List<string>();

        for (var i = 0; i < map.InterfaceMethods.Length; i++)
        {
            var declared = map.InterfaceMethods[i];
            if (declared.IsAbstract || declared.IsSpecialName || NotHooks.Contains(declared.Name))
                continue;

            if (map.TargetMethods[i].DeclaringType != typeof(IJotPlugin))
                hooks.Add(declared.Name);
        }

        hooks.Sort(StringComparer.Ordinal);
        return hooks;
    }

    /// <summary>True for a class Jot should make: an event plugin, a file type plugin, a file viewer plugin, a text format plugin, or any mix.</summary>
    private static bool IsPlugin(Type type) =>
        typeof(IJotPlugin).IsAssignableFrom(type) || typeof(IFileTypePlugin).IsAssignableFrom(type)
        || typeof(IFileViewerPlugin).IsAssignableFrom(type) || typeof(ITextFormatPlugin).IsAssignableFrom(type);

    private readonly record struct Problem(PluginStatus Status, string Reason);

    private readonly record struct Inspection(Version? Version, Problem? Problem);

    /// <summary>
    /// Reads the DLL's metadata without running any of it: that it is a .NET assembly, its version, and which
    /// version of the contract it was built against.
    /// </summary>
    private static Inspection Inspect(string dllPath)
    {
        try
        {
            using var stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
                return new Inspection(null, new Problem(PluginStatus.Failed, "The DLL is not a .NET assembly."));

            var metadata = pe.GetMetadataReader();
            var version = metadata.GetAssemblyDefinition().Version;

            Version? built = null;
            foreach (var handle in metadata.AssemblyReferences)
            {
                var reference = metadata.GetAssemblyReference(handle);
                if (metadata.GetString(reference.Name) == ContractAssemblyName)
                    built = reference.Version;
            }

            if (built is null)
                return new Inspection(version, new Problem(PluginStatus.Failed, "The DLL doesn't reference Jot.Plugins, so it can't hold a plugin."));

            var current = typeof(IJotPlugin).Assembly.GetName().Version!.Major;
            if (built.Major > current)
                return new Inspection(version, new Problem(PluginStatus.Refused,
                    $"Built for version {built.Major} of the plugin contract. This Jot has version {current}: it needs a newer Jot."));
            if (built.Major < OldestSupportedContractMajor)
                return new Inspection(version, new Problem(PluginStatus.Refused,
                    $"Built for version {built.Major} of the plugin contract, which this Jot no longer supports. The plugin needs updating."));

            return new Inspection(version, null);
        }
        catch (BadImageFormatException)
        {
            return new Inspection(null, new Problem(PluginStatus.Failed, "The DLL is not a .NET assembly."));
        }
    }

    private static PluginInfo Failed(string folder, PluginPlace place, Version? version, string reason, string? name = null) =>
        new(folder, name ?? Path.GetFileName(folder), version, PluginStatus.Failed, reason, [], [], place);

    /// <summary>The reason an exception gives, without the wrappers that reflection and static constructors put round it.</summary>
    internal static string Describe(Exception ex)
    {
        if (ex is ReflectionTypeLoadException load)
        {
            var reasons = load.LoaderExceptions.OfType<Exception>().Select(x => x.Message).Distinct().Take(3);
            return "A type in the DLL couldn't be loaded: " + string.Join("; ", reasons);
        }

        var inner = ex.GetBaseException();
        return $"{inner.GetType().Name}: {inner.Message}";
    }
}
