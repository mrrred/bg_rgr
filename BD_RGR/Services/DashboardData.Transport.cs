using System.Globalization;
using BD_RGR.Models;

namespace BD_RGR.Services;

internal sealed partial class DashboardData
{
    private sealed record TripTotal(long Trips, long Routes, long Passengers, decimal? Average);
    private sealed record PassengerDay(DateOnly Date, long Passengers);
    private sealed record RouteTotal(int Id, string Label, long Trips, long Passengers, decimal Average, long Vehicles);
    private sealed record TripDetail(DateOnly Date, string Label, long Passengers);
    private sealed record BusTotal(string Label, long Trips);
    private sealed record FreightTotal(long Shipments, long Trucks, decimal Mass);
    private sealed record FreightWeek(DateOnly Date, long Shipments);
    private sealed record CargoTotal(int Id, string Label, decimal Mass);
    private sealed record CargoDetail(DateOnly Date, string Truck, string Cargo, string Type, long Quantity, decimal Mass);
    private sealed record TruckTotal(int Id, string Label, long Shipments, long Days);
    private sealed record TruckBucket(int Id, string Bucket, long Shipments);

    private async Task Passenger(Build b, bool routesScreen, CancellationToken ct)
    {
        var selected = b.Value("route") is not null;
        var totals = b.Read<TripTotal>("summary", ct);
        if (routesScreen)
        {
            var ranking = b.Read<RouteTotal>("ranking", ct);
            var buses = selected ? b.Read<BusTotal>("buses", ct) : Task.FromResult(Array.Empty<BusTotal>());
            await Task.WhenAll(totals, ranking, buses);
            var total = totals.Result.Single();
            b.Card("DashboardActiveRoutes", total.Routes);
            b.Card("DashboardTripCount", total.Trips);
            b.Chart("DashboardRouteFrequency", "bar", Count,
                ranking.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Trips)), "route");
            b.Chart("DashboardAveragePassengers", "bar", People,
                ranking.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Average)), "route");
            if (selected)
                b.Table("DashboardRouteVehicles", ["Vehicle", "DashboardTripCount"],
                    buses.Result.Select(row => new object?[] { row.Label, row.Trips }));
            else
                b.Table("DashboardRouteSummary", ["Route", "DashboardTripCount", "DashboardPeople", "DashboardAveragePassengers", "DashboardVehicleCount"],
                    ranking.Result.Select(row => new object?[] { row.Label, row.Trips, row.Passengers, row.Average, row.Vehicles }));
            return;
        }

        var days = b.Read<PassengerDay>("daily", ct);
        var routes = selected ? Task.FromResult(Array.Empty<RouteTotal>()) : b.Read<RouteTotal>("routes", ct);
        var trips = selected ? b.Read<TripDetail>("trips", ct) : Task.FromResult(Array.Empty<TripDetail>());
        await Task.WhenAll(totals, days, routes, trips);
        var summary = totals.Result.Single();
        b.Card("DashboardPeople", summary.Passengers, People);
        b.Card("DashboardTripCount", summary.Trips);
        b.Card("DashboardAveragePassengers", summary.Average, People);
        b.Trend("PassengersByDay", "line", People, days.Result.Select(row => (row.Date, (decimal)row.Passengers)), "day");
        if (selected)
            b.Table("DashboardRouteTrips", ["FieldDate", "Vehicle", "FieldPassengerCount"],
                trips.Result.Select(row => new object?[] { row.Date, row.Label, row.Passengers }));
        else
        {
            b.Chart("DashboardPassengerRanking", "bar", People,
                routes.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Passengers)), "route");
            b.Table("DashboardPassengerRanking", ["Route", "DashboardPeople"],
                routes.Result.Select(row => new object?[] { row.Label, row.Passengers }));
        }
    }

    private async Task Freight(Build b, CancellationToken ct)
    {
        var totals = b.Read<FreightTotal>("summary", ct);
        var weeks = b.Read<FreightWeek>("weekly", ct);
        var types = b.Read<CargoTotal>("cargo-types", ct);
        var recent = b.Read<CargoDetail>("recent", ct);
        await Task.WhenAll(totals, weeks, types, recent);

        var summary = totals.Result.Single();
        b.Card("DashboardShipmentCount", summary.Shipments);
        b.Card("DashboardTruckCount", summary.Trucks);
        b.Card("DashboardCargoMass", summary.Mass, Mass);
        b.Trend("DashboardWeeklyShipments", "bar", Count, weeks.Result.Select(row => (row.Date, (decimal)row.Shipments)), "week");
        b.Chart("DashboardMassByType", "donut", Mass,
            types.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Mass)), "cargoType");
        b.Table("DashboardRecentCargo", ["FieldDate", "Truck", "Cargo", "CargoType", "FieldQuantity", "DashboardCargoMass"],
            recent.Result.Select(row => new object?[] { row.Date, row.Truck, row.Cargo, row.Type, row.Quantity, row.Mass }));
    }

    private async Task Trucks(Build b, CancellationToken ct)
    {
        var totals = b.Read<FreightTotal>("summary", ct);
        var ranking = b.Read<TruckTotal>("ranking", ct);
        var heat = b.Read<TruckBucket>("heat-map", ct, "grouping");
        await Task.WhenAll(totals, ranking, heat);

        var weekly = b.Value("grouping") == "weekdays";
        var buckets = weekly ? Enumerable.Range(1, 7).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray()
            : b.Dates("day").Select(ResourceReader.BoundsDate).ToArray();
        var labels = buckets.Select(bucket => weekly ? Label("DashboardWeekday" + bucket, localized: true) : Label(bucket));
        var cells = heat.Result.ToDictionary(row => (row.Id, row.Bucket), row => row.Shipments);
        b.Tables.Add(new("DashboardTruckHeat", [Label("Truck", localized: true), .. labels],
            ranking.Result.Select(truck => new object?[] { truck.Label }
                .Concat(buckets.Select(bucket => (object?)cells.GetValueOrDefault((truck.Id, bucket)))).ToArray()).ToArray(), true));

        var summary = totals.Result.Single();
        b.Card("DashboardShipmentCount", summary.Shipments);
        b.Card("DashboardActiveTrucks", summary.Trucks);
        b.Chart("DashboardTruckRanking", "bar", Count,
            ranking.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Shipments)), "truck");
        b.Table("DashboardTruckDays", ["Truck", "DashboardShipmentCount", "DashboardDays"],
            ranking.Result.Select(row => new object?[] { row.Label, row.Shipments, row.Days }));
    }
}
