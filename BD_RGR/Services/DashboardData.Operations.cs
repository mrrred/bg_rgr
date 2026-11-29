using BD_RGR.Models;

namespace BD_RGR.Services;

internal sealed partial class DashboardData
{
    private sealed record StatusCount(string Status, long Count, long Total);
    private sealed record GarageCount(string Label, string Status, long Count);
    private sealed record FleetVehicle(string Label, string Garage, string Category, string Status);
    private sealed record MileageRow(int Id, string Label, DateOnly? StartReading, DateOnly? EndReading, decimal? Distance, long Readings);
    private sealed record OdometerReading(DateOnly Date, int Mileage);
    private sealed record RepairTotal(long Repairs, decimal Cost, decimal? Average);
    private sealed record RepairMonth(DateOnly Date, long Repairs, decimal Cost);
    private sealed record VehicleCost(int Id, string Label, decimal Cost);
    private sealed record TeamTotal(long Repairs, long Brigades, long Operations);
    private sealed record BrigadeTotal(int Id, string Label, long Repairs, decimal Volume);
    private sealed record ComponentCount(string Label, string Operation, long Count);
    private sealed record StaffCount(string Event, long Count);
    private sealed record StaffMonth(DateOnly Date, string Event, long Count);
    private sealed record DepartmentCount(int Id, string Label, long Count);

    private async Task Fleet(Build b, CancellationToken ct)
    {
        var statuses = b.Read<StatusCount>("statuses", ct);
        var garages = b.Read<GarageCount>("by-garage", ct);
        var vehicles = b.Read<FleetVehicle>("vehicles", ct);
        await Task.WhenAll(statuses, garages, vehicles);

        var totals = statuses.Result.ToDictionary(row => row.Status, row => row.Count);
        var garageCounts = garages.Result.ToDictionary(row => (row.Label, row.Status), row => row.Count);
        var vehicleCount = statuses.Result.FirstOrDefault()?.Total ?? 0;
        b.Card("DashboardVehicleCount", vehicleCount);
        foreach (var status in Statuses)
            b.Card(status == "неисправен" ? "VehiclesRequiringRepair" : StatusTitle(status), totals.GetValueOrDefault(status),
                Count, "fleet", "status", status);
        b.Chart("DashboardStatusChart", "donut", Count, Statuses.Select(status =>
            (Label(StatusTitle(status), localized: true), (decimal?)totals.GetValueOrDefault(status))));
        b.Matrix("DashboardGarageStack", "stack", "Garage", garages.Result.Select(row => row.Label).Distinct().ToArray(),
            Statuses, StatusTitle, (garage, status) => garageCounts.GetValueOrDefault((garage, status)));
        var table = vehicleCount > vehicles.Result.Length ? "DashboardFleetTableLimited" : "DashboardFleetTable";
        b.Table(table, ["Vehicle", "Garage", "DashboardCategory", "Status"], vehicles.Result.Select(row =>
            new object?[] { row.Label, row.Garage, Label(CategoryTitle(row.Category), localized: true),
                Label(StatusTitle(row.Status), localized: true) }));
    }

    private async Task Mileage(Build b, CancellationToken ct)
    {
        var summary = b.Read<MileageRow>("summary", ct, "vehicle");
        var odometer = b.Read<OdometerReading>("odometer", ct, "vehicle");
        var ranking = b.Read<MileageRow>("ranking", ct);
        await Task.WhenAll(summary, odometer, ranking);

        var current = summary.Result.SingleOrDefault();
        b.Vehicle = current is null ? null : ResourceReader.Id(current.Id);
        b.Cards.Add(new("DashboardDistance", current?.Distance, Km, null, null, null, current?.StartReading, current?.EndReading));
        b.Card("DashboardReadings", current?.Readings ?? 0);
        b.Chart("DashboardOdometer", "line", Km, odometer.Result.Select(row =>
            (Label(ResourceReader.BoundsDate(row.Date)), (decimal?)row.Mileage)), categoryKey: "FieldDate");
        var sampled = (current?.Readings ?? 0) > odometer.Result.Count(row => row.Date >= b.From);
        b.Table(sampled ? "DashboardOdometerSampled" : "DashboardOdometer", ["FieldDate", "Mileage"],
            odometer.Result.Select(row => new object?[] { row.Date, row.Mileage }));
        b.Chart("DashboardMileageRanking", "bar", Km, ranking.Result.Where(row => row.Distance is not null)
            .Select(row => (Label(row.Label, row.Id), row.Distance)), "vehicle");
        b.Table("DashboardMileageRanking", ["Vehicle", "DashboardDistance", "DashboardStartReading", "DashboardEndReading"],
            ranking.Result.Select(row => new object?[] { row.Label, row.Distance, row.StartReading, row.EndReading }));
    }

    private async Task Repairs(Build b, CancellationToken ct)
    {
        var totals = b.Read<RepairTotal>("summary", ct);
        var months = b.Read<RepairMonth>("monthly", ct);
        var vehicles = b.Read<VehicleCost>("vehicles", ct);
        await Task.WhenAll(totals, months, vehicles);

        var total = totals.Result.Single();
        b.Card("Repair", total.Repairs);
        b.Card("DashboardRepairCost", total.Cost, Cost);
        b.Card("DashboardAverageCost", total.Average, Cost);
        b.Trend("DashboardMonthlyRepairs", "bar", Count, months.Result.Select(row => (row.Date, (decimal)row.Repairs)), "month");
        b.Trend("DashboardMonthlyCost", "bar", Cost, months.Result.Select(row => (row.Date, row.Cost)), "month");
        b.Chart("DashboardRepairRanking", "bar", Cost,
            vehicles.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Cost)), "vehicle");
    }

    private async Task Teams(Build b, CancellationToken ct)
    {
        var totals = b.Read<TeamTotal>("summary", ct);
        var brigades = b.Read<BrigadeTotal>("brigades", ct);
        var components = b.Read<ComponentCount>("components", ct);
        await Task.WhenAll(totals, brigades, components);

        var total = totals.Result.Single();
        b.Card("Repair", total.Repairs);
        b.Card("Brigade", total.Brigades);
        b.Card("DashboardOperationCount", total.Operations);
        b.Chart("DashboardRepairsByTeam", "bar", Count,
            brigades.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Repairs)), "brigade");
        var counts = components.Result.ToDictionary(row => (row.Label, row.Operation), row => row.Count);
        b.Matrix("DashboardOperationsByPart", "stack", "Component", components.Result.Select(row => row.Label).Distinct().ToArray(),
            ["ремонт", "замена"], key => key == "ремонт" ? "Enumoperationtype1" : "Enumoperationtype0",
            (part, type) => counts.GetValueOrDefault((part, type)));
        b.Table("DashboardTeamWork", ["Brigade", "Repair", "FieldWorkVolume"],
            brigades.Result.Select(row => new object?[] { row.Label, row.Repairs, row.Volume }));
    }

    private async Task Staff(Build b, CancellationToken ct)
    {
        var totals = b.Read<StaffCount>("summary", ct);
        var months = b.Read<StaffMonth>("monthly", ct);
        var departments = b.Read<DepartmentCount>("departments", ct);
        await Task.WhenAll(totals, months, departments);

        var events = totals.Result.ToDictionary(row => row.Event, row => row.Count);
        foreach (var (kind, title) in Events.Zip(EventTitles))
            b.Card(title, events.GetValueOrDefault(kind));
        var counts = months.Result.ToDictionary(row => (ResourceReader.BoundsDate(row.Date), row.Event), row => row.Count);
        var periods = counts.Count == 0 ? [] : b.Dates("month").Select(ResourceReader.BoundsDate).ToArray();
        b.Matrix("DashboardMonthlyEvents", "group", "DashboardMonthAxis", periods, Events, kind => EventTitles[Array.IndexOf(Events, kind)],
            (month, kind) => counts.GetValueOrDefault((month, kind)));
        b.Chart("DashboardDepartmentRanking", "bar", Count,
            departments.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Count)), "department");
    }
}
