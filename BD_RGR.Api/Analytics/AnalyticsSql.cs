namespace BD_RGR.Api.Analytics;

internal static partial class AnalyticsSql
{
    internal static readonly Dictionary<(string Dashboard, string Part), AnalyticsPart> Parts = new()
    {
        [("passengers", "summary")] = Period(TripSummary, "route"),
        [("passengers", "daily")] = Period(PassengerDays, "route"),
        [("passengers", "routes")] = Period(RoutesByPassengers, "route"),
        [("passengers", "trips")] = Period(TripDetails, "route"),
        [("routes", "summary")] = Period(TripSummary, "route"),
        [("routes", "ranking")] = Period(RoutesByTrips, "route"),
        [("routes", "buses")] = Period(BusTrips, "route"),
        [("freight", "summary")] = Period(FreightSummary, "truck", "cargoType"),
        [("freight", "weekly")] = Period(FreightWeeks, "truck", "cargoType"),
        [("freight", "cargo-types")] = Period(FreightByType, "truck", "cargoType"),
        [("freight", "recent")] = Period(RecentCargo, "truck", "cargoType"),
        [("trucks", "summary")] = Period(TruckSummary, "truck"),
        [("trucks", "ranking")] = Period(TruckRanking, "truck"),
        [("trucks", "heat-map")] = Period(TruckHeat, "truck", "grouping"),
        [("fleet", "statuses")] = Snapshot(FleetStatuses, "garage", "category", "status"),
        [("fleet", "by-garage")] = Snapshot(FleetGarages, "garage", "category", "status"),
        [("fleet", "vehicles")] = Snapshot(FleetVehicles, "garage", "category", "status"),
        [("mileage", "options")] = Snapshot(MileageVehicles, "garage", "category"),
        [("mileage", "ranking")] = Period(MileageRanking, "garage", "category"),
        [("mileage", "summary")] = Period(MileageSummary, "garage", "category", "vehicle"),
        [("mileage", "odometer")] = Period(Odometer, "garage", "category", "vehicle"),
        [("repairs", "summary")] = Period(RepairSummary, "vehicle", "brigade"),
        [("repairs", "monthly")] = Period(RepairMonths, "vehicle", "brigade"),
        [("repairs", "vehicles")] = Period(RepairsByVehicle, "vehicle", "brigade"),
        [("teams", "summary")] = Period(TeamSummary, "brigade", "component"),
        [("teams", "brigades")] = Period(RepairBrigades, "brigade", "component"),
        [("teams", "components")] = Period(OperationsByComponent, "brigade", "component"),
        [("staff", "summary")] = Period(StaffSummary, "department", "event"),
        [("staff", "monthly")] = Period(StaffMonths, "department", "event"),
        [("staff", "departments")] = Period(StaffDepartments, "department", "event")
    };

    private static AnalyticsPart Period(string sql, params string[] filters) => new(sql, true, filters);
    private static AnalyticsPart Snapshot(string sql, params string[] filters) => new(sql, false, filters);
}
