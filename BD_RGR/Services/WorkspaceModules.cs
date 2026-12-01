using System.IO;
using System.Reflection;
using BD_RGR.Models;

namespace BD_RGR.Services;

internal sealed class WorkspaceModules(WorkspaceContext context) : IDisposable
{
    private static readonly Dictionary<string, string> ModuleTypes = new(StringComparer.Ordinal)
    {
        ["BD_RGR.Tables.dll"] = "BD_RGR.Tables.TablesModule",
        ["BD_RGR.References.dll"] = "BD_RGR.References.ReferencesModule",
        ["BD_RGR.Documents.dll"] = "BD_RGR.Documents.DocumentsModule",
        ["BD_RGR.Analytics.dll"] = "BD_RGR.Analytics.AnalyticsModule",
        ["BD_RGR.Help.dll"] = "BD_RGR.Help.HelpModule",
        ["BD_RGR.Settings.dll"] = "BD_RGR.Settings.SettingsModule"
    };

    private readonly Dictionary<string, IWorkspaceModule> _loaded = new(StringComparer.Ordinal);

    public WorkspacePage Open(WorkspaceItem item)
    {
        if (item.ModuleName is not { } name || !ModuleTypes.TryGetValue(name, out var entryType))
            throw new AuthApiException("WorkspaceModuleUnavailable");
        if (!_loaded.TryGetValue(name, out var module))
        {
            try
            {
                var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, name));
                var type = assembly.GetType(entryType, throwOnError: true)!;
                module = (IWorkspaceModule)Activator.CreateInstance(type, context)!;
                _loaded.Add(name, module);
            }
            catch (Exception error) when (error is IOException or BadImageFormatException or TypeLoadException or
                MissingMethodException or TargetInvocationException or InvalidCastException)
            {
                throw new AuthApiException("WorkspaceModuleUnavailable");
            }
        }
        return module.Open(item);
    }

    public void Dispose()
    {
        foreach (var module in _loaded.Values)
            module.Dispose();
        _loaded.Clear();
    }
}
