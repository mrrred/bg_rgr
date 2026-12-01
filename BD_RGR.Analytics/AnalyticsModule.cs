using BD_RGR.Models;
using BD_RGR.Services;
using BD_RGR.ViewModels;
using BD_RGR.Views;

namespace BD_RGR.Analytics;

public sealed class AnalyticsModule : IWorkspaceModule
{
    private readonly AnalyticsViewModel _model;
    private readonly AnalyticsView _view;

    public AnalyticsModule(WorkspaceContext context)
    {
        _model = new(context.Api, context.Session, context.EndSession);
        _view = new() { DataContext = _model };
    }

    public WorkspacePage Open(WorkspaceItem item)
    {
        if (item is not { Kind: "analytics", Handler: { } handler } || !DashboardData.HasScreen(handler))
            throw new AuthApiException("WorkspaceModuleUnavailable");
        return new(_view, () => _model.StartAsync(handler), _model.Stop);
    }

    public void Dispose() => _model.Dispose();
}
