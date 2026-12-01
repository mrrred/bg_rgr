using BD_RGR.Api.Analytics;

namespace BD_RGR.Api.Data;

internal sealed record MenuItem(int Id, int? ParentId, string ItemKey, string TitleKey, string? ModuleName,
    string? Handler, string Kind, bool ShowInMenu, string Rights);

internal sealed class RoleAccess(string role, MenuItem[] items)
{
    private readonly Dictionary<(string Kind, string Handler), string> _rights = items
        .Where(item => item.Handler is not null)
        .ToDictionary(item => (item.Kind, item.Handler!), item => item.Rights);

    public string Role { get; } = role;
    public string Rights(string kind, string handler) => _rights.GetValueOrDefault((kind, handler)) ?? "";
    public bool Allows(string kind, string handler, char operation = 'R') => Rights(kind, handler).Contains(operation);
    public bool CanRead(string resource) => Allows("resource", resource);

    private static readonly Dictionary<string, string[]> ReportSources = new(StringComparer.Ordinal)
    {
        ["routes"] = ["route", "point"],
        ["cargo"] = ["cargo_transportation", "truck", "model"],
        ["mileage"] = ["vehicle_mileage_log", "vehicle"],
        ["manual"] = []
    };

    public bool CanOpenReport(string handler) => Allows("report", handler)
        && ReportSources.TryGetValue(handler, out var sources) && sources.All(CanRead);

    public IEnumerable<MenuItem> VisibleMenu()
    {
        var byId = items.ToDictionary(item => item.Id);
        var included = new HashSet<int>();
        foreach (var item in items.Where(item => item.ShowInMenu && item.Handler is not null))
        {
            var visible = item.Kind switch
            {
                "resource" => ResourceCatalog.Resources.ContainsKey(item.Handler!) && CanRead(item.Handler!),
                "report" => CanOpenReport(item.Handler!),
                "analytics" => AnalyticsEndpoints.CanOpen(this, item.Handler!),
                _ => Allows(item.Kind, item.Handler!)
            };
            if (!visible)
                continue;

            var path = new HashSet<int> { item.Id };
            var parentId = item.ParentId;
            while (parentId is { } id && byId.TryGetValue(id, out var parent) && parent.ShowInMenu &&
                parent.Kind == "group" && path.Add(id))
                parentId = parent.ParentId;
            if (parentId is null)
                included.UnionWith(path);
        }
        return items.Where(item => included.Contains(item.Id));
    }
}
