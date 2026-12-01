using BD_RGR.Models;
using BD_RGR.Tables;

namespace BD_RGR.References;

public sealed class ReferencesModule(WorkspaceContext context) : IWorkspaceModule
{
    private readonly TablesModule _tables = new(context);

    public WorkspacePage Open(WorkspaceItem item) => _tables.Open(item);
    public void Dispose() => _tables.Dispose();
}
