using BD_RGR.Api.Auth;
using Npgsql;
using Microsoft.AspNetCore.Mvc;

namespace BD_RGR.Api.Data;

internal sealed class DataEndpoints(AccountsDatabase accounts, SessionStore sessions, BusinessDatabase database,
    ILogger<DataEndpoints> logger)
{
    public async Task<IResult> RunAsync(HttpContext context, Func<RoleAccess, CancellationToken, Task<IResult>> action)
    {
        var databaseError = "DatabaseUnavailable";
        try
        {
            var ct = context.RequestAborted;
            var role = await sessions.ResolveRoleAsync(context, accounts, ct);
            if (role is null)
                throw new DataFailure("SessionExpired", 401);
            databaseError = "MenuConfigurationRequired";
            var access = await accounts.ReadRoleAccessAsync(role, ct);
            databaseError = "BusinessDatabaseUnavailable";
            return await action(access, ct);
        }
        catch (DataFailure e) { return Error(e.Code, e.Status, e.Field); }
        catch (AccountsConfigurationException e) { return Error("DatabaseConfiguration", 503, e.Field); }
        catch (PostgresException e)
        {
            logger.LogWarning("Business request failed with SQLSTATE {State}, constraint {Constraint}.", e.SqlState, e.ConstraintName);
            return e.SqlState switch
            {
                "42P01" or "42703" or "42501" when databaseError == "MenuConfigurationRequired" =>
                    Error("MenuConfigurationRequired", 503),
                "42501" => Error("OperationDenied", 403),
                "23503" or "23001" when HttpMethods.IsDelete(context.Request.Method) => Error("HasDependencies", 409),
                "23503" or "23001" => Error("InvalidReference", 409),
                "23505" => Error("DuplicateRow", 409, ResourceCatalog.UniqueFields.GetValueOrDefault(e.ConstraintName ?? "")),
                "23514" or "23502" or "22001" or "22003" or "22P02" => Error("ValidationFailed", 400, e.ColumnName),
                "42P01" or "42703" or "42883" or "3F000" when databaseError == "BusinessDatabaseUnavailable"
                    => Error("BusinessSchemaMismatch", 503),
                _ => Error(databaseError, 503)
            };
        }
        catch (Exception e) when (e is NpgsqlException or TimeoutException)
        {
            logger.LogWarning("Database connection or command failed ({Code}).", databaseError);
            return Error(databaseError, 503);
        }
    }

    public IResult Catalog(RoleAccess access) => Results.Ok(ResourceCatalog.Resources.Values
        .Where(t => access.CanRead(t.Name))
        .Select(t => new
        {
            t.Name, t.TitleKey, t.IsVehicleSubtype,
            passportFieldCount = t.IsVehicleSubtype ? ResourceCatalog.Vehicle.Fields.Length : 0,
            rights = CrudRights(access.Rights("resource", t.Name)),
            queryFields = t.ReadFields.Select(field => field.Name).Prepend("id"),
            fields = t.DisplayFields.Select(f => new
            {
                f.Name, f.TitleKey, f.Kind, f.Nullable, f.MaxLength, f.Target, f.Default,
                choices = f.Choices?.Select(c => new { c.Value, c.TitleKey })
            })
        }));

    public async Task<IResult> ListAsync(RoleAccess access, string resource, int? id, string? q, string? sort,
        bool? desc, int? limit, long? offset, string? relatedField, int? relatedId, string? fields,
        bool? labels, int? afterId, string? latestBy, string[] filters, CancellationToken ct)
    {
        var table = Check(access, resource, 'R');
        if (id is <= 0)
            throw new DataFailure("InvalidField");
        var read = ResourceRead.Parse(table, limit, offset, fields, labels, sort, desc, afterId, latestBy, filters);

        Field? filter = null;
        Resource? related = null;
        if (relatedField is not null || relatedId is not null)
        {
            filter = table.DisplayFields.SingleOrDefault(f => f.Name == relatedField && f.Target is not null);
            if (filter is null || relatedId is not > 0)
                throw new DataFailure("InvalidField");
            related = Check(access, filter.Target!, 'R');
        }

        await using var db = await database.OpenAsync(access.Role, ct);
        if (related is not null && !await TableQueries.ExistsAsync(db, null, related, relatedId!.Value, ct))
            throw new DataFailure("RowNotFound", 404);

        var data = await TableQueries.ListAsync(db, table, read, Query(q), id, filter, relatedId, access.CanRead, ct);
        if (id is null)
            return Results.Ok(data);
        return data.Rows.SingleOrDefault() is { } row ? Results.Ok(row) : Error("RowNotFound", 404);
    }

    public async Task<IResult> LookupAsync(RoleAccess access, string resource, string field, string? q, int? selected, CancellationToken ct)
    {
        var table = Check(access, resource, 'R');
        var reference = table.DisplayFields.SingleOrDefault(f => f.Name == field && f.Target is not null)
            ?? throw new DataFailure("InvalidField");
        var lookup = Check(access, reference.Target!, 'R');
        await using var db = await database.OpenAsync(access.Role, ct);
        return Results.Ok(await TableQueries.LookupAsync(db, lookup, Query(q), selected, ct));
    }

    public async Task<IResult> SaveAsync(RoleAccess access, string resource, int? id, Dictionary<string, string?> values,
        CancellationToken ct)
    {
        var table = Check(access, resource, id is null ? 'W' : 'E');
        await using var db = await database.OpenAsync(access.Role, ct);
        var savedId = await TableWrites.SaveAsync(db, table, access, id, values, ct);
        return id is null ? Results.Created($"/tables/{resource}/{savedId}", new { id = savedId }) : Results.Ok(new { id = savedId });
    }

    public async Task<IResult> DeleteAsync(RoleAccess access, string resource, int id, CancellationToken ct)
    {
        var table = Check(access, resource, 'D');
        await using var db = await database.OpenAsync(access.Role, ct);
        await TableWrites.DeleteAsync(db, table, id, access.Role, ct);
        return Results.NoContent();
    }

    private static Resource Check(RoleAccess access, string name, char operation)
    {
        if ((name == "vehicle" && operation != 'R') || !ResourceCatalog.Resources.TryGetValue(name, out var table))
            throw new DataFailure("RowNotFound", 404);
        if (!access.Allows("resource", name, operation))
            throw new DataFailure("OperationDenied", 403);

        return table;
    }

    private static string CrudRights(string rights) => string.Concat(
        rights.Contains('W') ? "C" : "", rights.Contains('R') ? "R" : "",
        rights.Contains('E') ? "U" : "", rights.Contains('D') ? "D" : "");

    private static string Query(string? query) => query is { Length: > 200 }
        ? throw new DataFailure("InvalidField")
        : query?.Trim() ?? "";

    private static IResult Error(string code, int status, string? field = null) =>
        Results.Json(new { code, field }, statusCode: status);
}

internal static class DataRouting
{
    public static void MapDataEndpoints(this WebApplication app)
    {
        app.MapGet("/menu", (HttpContext ctx, DataEndpoints api) =>
            api.RunAsync(ctx, (access, _) => Task.FromResult(Results.Ok(access.VisibleMenu()))));
        app.MapGet("/reports/{template}/access", (HttpContext ctx, DataEndpoints api, string template) =>
            api.RunAsync(ctx, (access, _) => Task.FromResult(access.CanOpenReport(template)
                ? Results.NoContent() : throw new DataFailure("OperationDenied", 403))));
        app.MapGet("/tables", (HttpContext ctx, DataEndpoints api) =>
            api.RunAsync(ctx, (access, _) => Task.FromResult(api.Catalog(access))));
        app.MapGet("/tables/{resource}", (HttpContext ctx, DataEndpoints api, string resource, string? q,
            string? sort, bool? desc, int? limit, long? offset, string? relatedField, int? relatedId, string? fields,
            bool? labels, int? afterId, string? latestBy, [FromQuery(Name = "filter")] string[] filters) =>
            api.RunAsync(ctx, (access, ct) => api.ListAsync(access, resource, null, q, sort, desc, limit, offset,
                relatedField, relatedId, fields, labels, afterId, latestBy, filters, ct)));
        app.MapGet("/tables/{resource}/{id:int}", (HttpContext ctx, DataEndpoints api, string resource, int id) =>
            api.RunAsync(ctx, (access, ct) => api.ListAsync(access, resource, id, null, null, null, null, null, null, null, null, null, null, null, [], ct)));
        app.MapGet("/lookups/{resource}/{field}", (HttpContext ctx, DataEndpoints api, string resource,
            string field, string? q, int? selected) =>
            api.RunAsync(ctx, (access, ct) => api.LookupAsync(access, resource, field, q, selected, ct)));
        app.MapPost("/tables/{resource}", (HttpContext ctx, DataEndpoints api, string resource, Dictionary<string, string?> values) =>
            api.RunAsync(ctx, (access, ct) => api.SaveAsync(access, resource, null, values, ct)));
        app.MapPut("/tables/{resource}/{id:int}", (HttpContext ctx, DataEndpoints api, string resource, int id,
            Dictionary<string, string?> values) =>
            api.RunAsync(ctx, (access, ct) => api.SaveAsync(access, resource, id, values, ct)));
        app.MapDelete("/tables/{resource}/{id:int}", (HttpContext ctx, DataEndpoints api, string resource, int id) =>
            api.RunAsync(ctx, (access, ct) => api.DeleteAsync(access, resource, id, ct)));
    }
}
