namespace BD_RGR.Api.Analytics;

internal static partial class AnalyticsSql
{
    internal static readonly Dictionary<(string Dashboard, string Part), AnalyticsPart> Parts = new()
    {
        [("passengers", "daily")] = Period(PassengerDays, "route"),
        [("passengers", "routes")] = Period(RoutesByPassengers, "route"),
        [("routes", "ranking")] = Period(RoutesByTrips, "route"),
        [("freight", "weekly")] = Period(FreightWeeks, "truck", "cargoType"),
        [("freight", "cargo-types")] = Period(FreightByType, "truck", "cargoType"),
        [("trucks", "ranking")] = Period(TruckRanking, "truck"),
        [("trucks", "heat-map")] = Period(TruckHeat, "truck", "grouping"),
        [("fleet", "statuses")] = Snapshot(FleetStatuses, "garage", "category", "status"),
        [("fleet", "by-garage")] = Snapshot(FleetGarages, "garage", "category", "status"),
        [("mileage", "options")] = Snapshot(MileageVehicles, "garage", "category"),
        [("mileage", "ranking")] = Period(MileageRanking, "garage", "category"),
        [("mileage", "summary")] = Period(MileageSelection, "garage", "category", "vehicle"),
        [("mileage", "odometer")] = Period(Odometer, "garage", "category", "vehicle"),
        [("repairs", "monthly")] = Period(RepairMonths, "vehicle", "brigade"),
        [("repairs", "vehicles")] = Period(RepairsByVehicle, "vehicle", "brigade"),
        [("teams", "brigades")] = Period(RepairBrigades, "brigade", "component"),
        [("teams", "components")] = Period(OperationsByComponent, "brigade", "component"),
        [("staff", "monthly")] = Period(StaffMonths, "department", "event"),
        [("staff", "departments")] = Period(StaffDepartments, "department", "event")
    };

    private static AnalyticsPart Period(string sql, params string[] filters) => new(sql, true, filters);
    private static AnalyticsPart Snapshot(string sql, params string[] filters) => new(sql, false, filters);
}
