using BD_RGR.Models;

namespace BD_RGR.Services;

public sealed partial class AuthApiClient
{
    internal Task<T[]> AnalyticsAsync<T>(Session session, string dashboard, string part, DateOnly? from, DateOnly? to,
        IEnumerable<KeyValuePair<string, string?>> filters, CancellationToken ct)
    {
        var query = new List<string>();
        if (from is { } start && to is { } end)
        {
            query.Add($"from={ResourceReader.BoundsDate(start)}");
            query.Add($"to={ResourceReader.BoundsDate(end)}");
        }
        query.AddRange(filters.Where(filter => filter.Value is not null).Select(filter =>
            $"{Uri.EscapeDataString(filter.Key)}={Uri.EscapeDataString(filter.Value!)}"));
        var url = $"analytics/{dashboard}/{part}";
        if (query.Count > 0)
            url += $"?{string.Join('&', query)}";
        return GetAsync<T[]>(session, url, ct);
    }
}
