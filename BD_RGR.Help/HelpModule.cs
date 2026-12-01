using BD_RGR.Models;
using BD_RGR.Services;
using BD_RGR.Views;

namespace BD_RGR.Help;

public sealed class HelpModule : IWorkspaceModule
{
    public HelpModule(WorkspaceContext context) => ArgumentNullException.ThrowIfNull(context);

    public WorkspacePage Open(WorkspaceItem item) => item.Handler switch
    {
        "UserGuide" => new(new HelpView()),
        "About" => new(new AboutView()),
        _ => throw new AuthApiException("WorkspaceModuleUnavailable")
    };

    public void Dispose() { }
}
