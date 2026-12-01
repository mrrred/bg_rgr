using System.Globalization;
using BD_RGR.Api.Data;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using NpgsqlTypes;

namespace BD_RGR.Api.Analytics;

internal static class AnalyticsEndpoints
{
    private static readonly Dictionary<string, string[]> Requirements = new(StringComparer.Ordinal)
    {
        ["passengers"] = ["trip", "route", "passenger_vehicle"],
        ["routes"] = ["trip", "route", "passenger_vehicle"],
        ["freight"] = ["cargo_transportation", "truck", "transported_cargo", "cargo", "cargo_type"],
        ["trucks"] = ["cargo_transportation", "truck"],
        ["fleet"] = ["vehicle", "garage", "passenger_vehicle", "truck", "auxiliary_vehicle"],
        ["mileage"] = ["vehicle", "garage", "passenger_vehicle", "truck", "auxiliary_vehicle", "vehicle_mileage_log"],
        ["repairs"] = ["repair", "vehicle", "brigade"],
        ["teams"] = ["repair", "brigade", "component_operation", "component"],
        ["staff"] = ["employment_record", "department"]
    };

    internal static bool CanOpen(RoleAccess access, string dashboard) => access.Allows("analytics", dashboard)
        && Requirements.TryGetValue(dashboard, out var resources) && resources.All(access.CanRead);

    private static readonly Dictionary<string, string[]> Choices = new(StringComparer.Ordinal)
    {
        ["category"] = ["passenger", "freight", "auxiliary"],
        ["status"] = ["исправен", "в ремонте", "неисправен", "списан"],
        ["grouping"] = ["dates", "weekdays"],
        ["event"] = ["прием", "перевод", "увольнение"]
    };

    public static void MapAnalytics(this WebApplication app) =>
        app.MapGet("/analytics/{dashboard}/{part}",
            (HttpContext context, string dashboard, string part, DataEndpoints access, BusinessDatabase database, IMemoryCache cache) =>
                access.RunAsync(context, (access, ct) => ReadAsync(context.Request.Query, dashboard, part, access, database, cache, ct)));

    private static async Task<IResult> ReadAsync(IQueryCollection filters, string dashboard, string part, RoleAccess access,
        BusinessDatabase database, IMemoryCache cache, CancellationToken ct)
    {
        if (!Requirements.ContainsKey(dashboard) ||
            !AnalyticsSql.Parts.TryGetValue((dashboard, part), out var query))
            throw new DataFailure("RowNotFound", 404);
        if (!CanOpen(access, dashboard))
            throw new DataFailure("OperationDenied", 403);

        // Reference choices use a short role-scoped cache. Metrics are read afresh on every refresh.
        var cacheKey = dashboard == "mileage" && part == "options" && filters.Count == 0
            ? (dashboard, part, access.Role)
            : ((string, string, string)?)null;
        if (cacheKey is { } key && cache.TryGetValue<string>(key, out var cached))
            return Results.Text(cached, "application/json");

        await using var command = new NpgsqlCommand(
            $"SELECT coalesce(json_agg(row_to_json(result)), '[]'::json)::text FROM ({query.Sql}) AS result");
        Bind(command, query, filters);
        await using var connection = await database.OpenAsync(access.Role, ct);
        command.Connection = connection;
        var json = (string)(await command.ExecuteScalarAsync(ct))!;
        if (cacheKey is { } saveKey)
            cache.Set(saveKey, json, TimeSpan.FromSeconds(5));
        return Results.Text(json, "application/json");
    }

    private static void Bind(NpgsqlCommand command, AnalyticsPart query, IQueryCollection filters)
    {
        foreach (var (key, values) in filters)
            if (values.Count != 1 || (!query.Filters.Contains(key) && !(query.Period && key is "from" or "to")))
                throw new DataFailure("InvalidField", field: key);

        if (query.Period)
        {
            if (!DateOnly.TryParseExact(filters["from"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
                !DateOnly.TryParseExact(filters["to"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
                to < from)
                throw new DataFailure("AnalyticsPeriodInvalid");
            command.Parameters.AddWithValue("from", NpgsqlDbType.Date, from);
            command.Parameters.AddWithValue("to", NpgsqlDbType.Date, to);
        }

        foreach (var key in query.Filters)
        {
            var value = filters[key].FirstOrDefault();
            if (Choices.TryGetValue(key, out var choices))
            {
                if (value is not null && !choices.Contains(value))
                    throw new DataFailure("InvalidField", field: key);
                command.Parameters.AddWithValue(key, NpgsqlDbType.Text, (object?)value ?? DBNull.Value);
            }
            else
            {
                object parameter = DBNull.Value;
                if (value is not null)
                {
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                        throw new DataFailure("InvalidField", field: key);
                    parameter = id;
                }
                command.Parameters.AddWithValue(key, NpgsqlDbType.Integer, parameter);
            }
        }
    }
}

internal sealed record AnalyticsPart(string Sql, bool Period, string[] Filters);
