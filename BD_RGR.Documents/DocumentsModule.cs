using BD_RGR.Models;
using BD_RGR.Services;
using BD_RGR.ViewModels;
using BD_RGR.Views;

namespace BD_RGR.Documents;

public sealed class DocumentsModule : IWorkspaceModule
{
    private readonly WorkspaceContext _context;
    private readonly DocumentsViewModel _model;
    private readonly DocumentsView _view;

    public DocumentsModule(WorkspaceContext context)
    {
        _context = context;
        _model = new(context.Api, context.Session, context.EndSession);
        _model.PropertyChanged += ModelChanged;
        _view = new() { DataContext = _model };
    }

    public WorkspacePage Open(WorkspaceItem item)
    {
        if (item is not { Kind: "report", Handler: "routes" or "cargo" or "mileage" or "manual" })
            throw new AuthApiException("WorkspaceModuleUnavailable");
        return new(_view, () => { _model.Open(item.Handler); return Task.CompletedTask; }, CanLeave: () => _model.IsReady);
    }

    private void ModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentsViewModel.IsReady))
            _context.StateChanged();
    }

    public void Dispose()
    {
        _model.PropertyChanged -= ModelChanged;
        _model.Dispose();
    }
}
