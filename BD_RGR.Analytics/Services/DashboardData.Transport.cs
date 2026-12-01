using System.Globalization;
using BD_RGR.Models;

namespace BD_RGR.Services;

internal sealed partial class DashboardData
{
    private sealed record PassengerDay(DateOnly Date, long Passengers);
    private sealed record RouteTotal(int Id, string Label, long Trips, long Passengers, decimal Average);
    private sealed record FreightWeek(DateOnly Date, long Shipments);
    private sealed record CargoTotal(int Id, string Label, decimal Mass);
    private sealed record TruckTotal(int Id, string Label, long Shipments);
    private sealed record TruckBucket(int Id, string Bucket, long Shipments);

    private async Task Passenger(Build b, bool routesScreen, CancellationToken ct)
    {
        if (routesScreen)
        {
            var ranking = await b.Read<RouteTotal>("ranking", ct);
            b.Chart("DashboardRouteFrequency", "bar", Count,
                ranking.Select(row => (Label(row.Label, row.Id), (decimal?)row.Trips)), "route", horizontal: true);
            b.Chart("DashboardAveragePassengers", "bar", People,
                ranking.Select(row => (Label(row.Label, row.Id), (decimal?)row.Average)), "route", horizontal: true);
            return;
        }

        var days = b.Read<PassengerDay>("daily", ct);
        var routes = b.Read<RouteTotal>("routes", ct);
        await Task.WhenAll(days, routes);
        b.Trend("PassengersByDay", "line", People, days.Result.Select(row => (row.Date, (decimal)row.Passengers)), "day", fullWidth: true);
        b.Chart("DashboardPassengerRanking", "bar", People,
            routes.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Passengers)), "route", fullWidth: true, horizontal: true);
    }

    private async Task Freight(Build b, CancellationToken ct)
    {
        var weeks = b.Read<FreightWeek>("weekly", ct, "cargoType");
        var types = b.Read<CargoTotal>("cargo-types", ct);
        await Task.WhenAll(weeks, types);

        b.Trend("DashboardWeeklyShipments", "bar", Count, weeks.Result.Select(row => (row.Date, (decimal)row.Shipments)), "week");
        b.Chart("DashboardMassByType", "donut", Mass,
            types.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Mass)), "cargoType");
    }

    private async Task Trucks(Build b, CancellationToken ct)
    {
        var ranking = b.Read<TruckTotal>("ranking", ct);
        var heat = b.Read<TruckBucket>("heat-map", ct, "grouping");
        await Task.WhenAll(ranking, heat);

        var weekly = b.Value("grouping") == "weekdays";
        var buckets = weekly ? Enumerable.Range(1, 7).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray()
            : b.Dates("day").Select(ResourceReader.BoundsDate).ToArray();
        var labels = buckets.Select(bucket => weekly ? Label("DashboardWeekday" + bucket, localized: true) : Label(bucket));
        var cells = heat.Result.ToDictionary(row => (row.Id, row.Bucket), row => row.Shipments);
        b.HeatMap = new("DashboardTruckHeat", labels.ToArray(), ranking.Result.Select(truck =>
            new DashboardHeatRow(truck.Label, buckets.Select(bucket => cells.GetValueOrDefault((truck.Id, bucket))).ToArray())).ToArray());

        b.Chart("DashboardTruckRanking", "bar", Count,
            ranking.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Shipments)), "truck", fullWidth: true);
    }
}
