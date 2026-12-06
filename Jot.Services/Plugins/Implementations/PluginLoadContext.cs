using System.Reflection;
using System.Runtime.Loader;

namespace Jot.Services.Plugins.Implementations;

/// <summary>
/// Where one plugin's assemblies live, so its dependencies come from its own folder and can't clash with Jot's
/// or another plugin's. Never holds <c>Jot.Plugins</c>: that always comes from Jot, so the plugin's
/// <c>IJotPlugin</c> is the same type Jot sees.
/// </summary>
internal sealed class PluginLoadContext(string pluginPath)
    : AssemblyLoadContext($"plugin: {Path.GetFileNameWithoutExtension(pluginPath)}")
{
    private readonly AssemblyDependencyResolver _resolver = new(pluginPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Null hands the request on to the default context, which has the copy Jot was built with.
        if (string.Equals(assemblyName.Name, PluginLoader.ContractAssemblyName, StringComparison.OrdinalIgnoreCase))
            return null;

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }
}
