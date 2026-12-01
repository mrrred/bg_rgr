using BD_RGR.Models;
using BD_RGR.Services;
using BD_RGR.ViewModels;
using BD_RGR.Views;

namespace BD_RGR.Tables;

public sealed class TablesModule : IWorkspaceModule
{
    private readonly WorkspaceContext _context;
    private readonly BusinessTableViewModel _model;
    private readonly BusinessTableView _view;

    public TablesModule(WorkspaceContext context)
    {
        _context = context;
        _model = new(context.Api, context.Session, context.EndSession);
        _model.PropertyChanged += ModelChanged;
        _view = new() { DataContext = _model };
    }

    public WorkspacePage Open(WorkspaceItem item)
    {
        if (item is not { Kind: "resource", Handler: { } resource })
            throw new AuthApiException("WorkspaceModuleUnavailable");
        return new(_view, () => _model.OpenAsync(resource, item.TitleKey),
            CanLeave: () => !_model.Busy, TitleKey: () => _model.VisibleTitleKey);
    }

    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BusinessTableViewModel.Busy) or nameof(BusinessTableViewModel.VisibleTitleKey))
            _context.StateChanged();
    }

    public void Dispose()
    {
        _model.PropertyChanged -= ModelChanged;
        _model.Dispose();
    }
}
