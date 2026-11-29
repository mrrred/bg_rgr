using BD_RGR.Models;

namespace BD_RGR.Services;

internal sealed partial class DashboardData
{
    private sealed record StatusCount(string Status, long Count);
    private sealed record GarageCount(string Label, string Status, long Count);
    private sealed record SelectedMileage(int Id);
    private sealed record MileageRow(int Id, string Label, decimal? Distance);
    private sealed record OdometerReading(DateOnly Date, int Mileage);
    private sealed record RepairMonth(DateOnly Date, long Repairs, decimal Cost);
    private sealed record VehicleCost(int Id, string Label, decimal Cost);
    private sealed record BrigadeTotal(int Id, string Label, long Repairs);
    private sealed record ComponentCount(string Label, string Operation, long Count);
    private sealed record StaffMonth(DateOnly Date, string Event, long Count);
    private sealed record DepartmentCount(int Id, string Label, long Count);

    private async Task Fleet(Build b, CancellationToken ct)
    {
        var statuses = b.Read<StatusCount>("statuses", ct);
        var garages = b.Read<GarageCount>("by-garage", ct);
        await Task.WhenAll(statuses, garages);

        var totals = statuses.Result.ToDictionary(row => row.Status, row => row.Count);
        var garageCounts = garages.Result.ToDictionary(row => (row.Label, row.Status), row => row.Count);
        b.Chart("DashboardStatusChart", "donut", Count, Statuses.Select(status =>
            (new DashboardLabel(StatusTitle(status), status, true), (decimal?)totals.GetValueOrDefault(status))), "status");
        b.Matrix("DashboardGarageStack", "stack", "Garage", garages.Result.Select(row => row.Label).Distinct().ToArray(),
            Statuses, StatusTitle, (garage, status) => garageCounts.GetValueOrDefault((garage, status)));
    }

    private async Task Mileage(Build b, CancellationToken ct)
    {
        // Resolves the vehicle selected by the server even when there are no odometer points.
        var selected = b.Read<SelectedMileage>("summary", ct, "vehicle");
        var odometer = b.Read<OdometerReading>("odometer", ct, "vehicle");
        var ranking = b.Read<MileageRow>("ranking", ct);
        await Task.WhenAll(selected, odometer, ranking);

        b.Vehicle = selected.Result.SingleOrDefault() is { } vehicle ? ResourceReader.Id(vehicle.Id) : null;
        b.Chart("DashboardOdometer", "line", Km, odometer.Result.Select(row =>
            (Label(ResourceReader.BoundsDate(row.Date)), (decimal?)row.Mileage)), categoryKey: "FieldDate");
        b.Chart("DashboardMileageRanking", "bar", Km, ranking.Result.Where(row => row.Distance is not null)
            .Select(row => (Label(row.Label, row.Id), row.Distance)), "vehicle");
    }

    private async Task Repairs(Build b, CancellationToken ct)
    {
        var months = b.Read<RepairMonth>("monthly", ct);
        var vehicles = b.Read<VehicleCost>("vehicles", ct);
        await Task.WhenAll(months, vehicles);

        b.Trend("DashboardMonthlyRepairs", "bar", Count, months.Result.Select(row => (row.Date, (decimal)row.Repairs)), "month");
        b.Trend("DashboardMonthlyCost", "bar", Cost, months.Result.Select(row => (row.Date, row.Cost)), "month");
        b.Chart("DashboardRepairRanking", "bar", Cost,
            vehicles.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Cost)), "vehicle");
    }

    private async Task Teams(Build b, CancellationToken ct)
    {
        var brigades = b.Read<BrigadeTotal>("brigades", ct);
        var components = b.Read<ComponentCount>("components", ct);
        await Task.WhenAll(brigades, components);

        b.Chart("DashboardRepairsByTeam", "bar", Count,
            brigades.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Repairs)), "brigade");
        var counts = components.Result.ToDictionary(row => (row.Label, row.Operation), row => row.Count);
        b.Matrix("DashboardOperationsByPart", "stack", "Component", components.Result.Select(row => row.Label).Distinct().ToArray(),
            ["ремонт", "замена"], key => key == "ремонт" ? "Enumoperationtype1" : "Enumoperationtype0",
            (part, type) => counts.GetValueOrDefault((part, type)));
    }

    private async Task Staff(Build b, CancellationToken ct)
    {
        var months = b.Read<StaffMonth>("monthly", ct);
        var departments = b.Read<DepartmentCount>("departments", ct);
        await Task.WhenAll(months, departments);

        var counts = months.Result.ToDictionary(row => (ResourceReader.BoundsDate(row.Date), row.Event), row => row.Count);
        var periods = counts.Count == 0 ? [] : b.Dates("month").Select(ResourceReader.BoundsDate).ToArray();
        b.Matrix("DashboardMonthlyEvents", "group", "DashboardMonthAxis", periods, Events, kind => EventTitles[Array.IndexOf(Events, kind)],
            (month, kind) => counts.GetValueOrDefault((month, kind)));
        b.Chart("DashboardDepartmentRanking", "bar", Count,
            departments.Result.Select(row => (Label(row.Label, row.Id), (decimal?)row.Count)), "department");
    }
}
