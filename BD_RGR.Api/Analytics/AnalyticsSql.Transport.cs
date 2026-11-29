namespace BD_RGR.Api.Analytics;

internal static partial class AnalyticsSql
{
    private const string TripFilter = """
        WITH trips AS (
            SELECT date, route_id, passenger_vehicle_id, passenger_count
            FROM public.trip
            WHERE date BETWEEN @from AND @to AND (@route IS NULL OR route_id = @route)
        )
        """;

    private const string PassengerDays = TripFilter + """
        SELECT date, sum(passenger_count) AS passengers
        FROM trips GROUP BY date ORDER BY date
        """;

    private const string RouteTotals = TripFilter + """
        SELECT t.route_id AS id, coalesce(nullif(concat_ws(' · ', r.number, r.name), ''), '#' || t.route_id) AS label,
               count(*) AS trips, sum(t.passenger_count) AS passengers, avg(t.passenger_count) AS average,
               count(DISTINCT t.passenger_vehicle_id) AS vehicles
        FROM trips t LEFT JOIN public.route r ON r.id = t.route_id
        GROUP BY t.route_id, r.number, r.name
        """;

    private const string RoutesByPassengers = RouteTotals + """ ORDER BY passengers DESC, label, id """;
    private const string RoutesByTrips = RouteTotals + """ ORDER BY trips DESC, label, id """;

    private const string ShipmentFilter = """
        WITH shipments AS (
            SELECT id, date, truck_id FROM public.cargo_transportation
            WHERE date BETWEEN @from AND @to AND (@truck IS NULL OR truck_id = @truck)
        )
        """;

    private const string FreightPositions = ShipmentFilter + """
        , positions AS (
            SELECT s.id AS shipment_id, c.cargo_type_id, p.quantity * c.mass AS mass
            FROM shipments s
            JOIN public.transported_cargo p ON p.cargo_transportation_id = s.id
            JOIN public.cargo c ON c.id = p.cargo_id
            WHERE @cargoType IS NULL OR c.cargo_type_id = @cargoType
        ), matches AS (
            SELECT s.date FROM shipments s
            WHERE @cargoType IS NULL OR EXISTS (SELECT 1 FROM positions p WHERE p.shipment_id = s.id)
        )
        """;

    private const string FreightWeeks = FreightPositions + """
        SELECT date_trunc('week', date::timestamp)::date AS date, count(*) AS shipments
        FROM matches GROUP BY 1 ORDER BY 1
        """;

    private const string FreightByType = FreightPositions + """
        SELECT p.cargo_type_id AS id, coalesce(t.name, '#' || p.cargo_type_id) AS label, sum(p.mass) AS mass
        FROM positions p LEFT JOIN public.cargo_type t ON t.id = p.cargo_type_id
        GROUP BY p.cargo_type_id, t.name ORDER BY mass DESC, label, id
        """;

    private const string TruckRanking = ShipmentFilter + """
        SELECT s.truck_id AS id, coalesce(v.registration_number, '#' || s.truck_id) AS label,
               count(*) AS shipments, count(DISTINCT s.date) AS days
        FROM shipments s LEFT JOIN public.truck tr ON tr.id = s.truck_id
        LEFT JOIN public.vehicle v ON v.id = tr.vehicle_id
        GROUP BY s.truck_id, v.registration_number ORDER BY shipments DESC, label, id
        """;

    private const string TruckHeat = ShipmentFilter + """
        SELECT s.truck_id AS id, coalesce(v.registration_number, '#' || s.truck_id) AS label,
               CASE WHEN @grouping = 'weekdays' THEN extract(isodow FROM s.date)::int::text
                    ELSE to_char(s.date, 'YYYY-MM-DD') END AS bucket,
               count(*) AS shipments
        FROM shipments s LEFT JOIN public.truck tr ON tr.id = s.truck_id
        LEFT JOIN public.vehicle v ON v.id = tr.vehicle_id
        GROUP BY 1, 2, 3 ORDER BY id, bucket
        """;
}
