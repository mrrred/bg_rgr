using BD_RGR.Models;
using BD_RGR.Services;
using BD_RGR.Views;

namespace BD_RGR.Settings;

public sealed class SettingsModule(WorkspaceContext context) : IWorkspaceModule
{
    public WorkspacePage Open(WorkspaceItem item) => item.Handler switch
    {
        "Settings" => new(new SettingsView { DataContext = context.Preferences }),
        "ChangePassword" => new(new PasswordView(context.ChangePassword)),
        _ => throw new AuthApiException("WorkspaceModuleUnavailable")
    };

    public void Dispose() { }
}
