using System.Windows;
using BD_RGR.Services;

namespace BD_RGR.Models;

public sealed record WorkspaceItem(int Id, int? ParentId, string ItemKey, string TitleKey,
    string? ModuleName, string? Handler, string Kind);

public sealed record WorkspaceContext(AuthApiClient Api, Session Session, ProfileSettings Preferences,
    Action<AuthNotice> EndSession, Action StateChanged, Func<string, string, string, Task> ChangePassword);

public sealed record WorkspacePage(FrameworkElement View, Func<Task>? Enter = null, Action? Leave = null,
    Func<bool>? CanLeave = null, Func<string?>? TitleKey = null);

public interface IWorkspaceModule : IDisposable
{
    WorkspacePage Open(WorkspaceItem item);
}
