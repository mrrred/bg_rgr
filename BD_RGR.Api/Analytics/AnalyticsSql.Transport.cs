namespace BD_RGR.Api.Analytics;

internal static partial class AnalyticsSql
{
    private const string TripFilter = """
        WITH trips AS (
            SELECT id, date, route_id, passenger_vehicle_id, passenger_count
            FROM public.trip
            WHERE date BETWEEN @from AND @to AND (@route IS NULL OR route_id = @route)
        )
        """;

    private const string TripSummary = TripFilter + """
        SELECT count(*) AS trips, count(DISTINCT route_id) AS routes, coalesce(sum(passenger_count), 0) AS passengers,
               avg(passenger_count) AS average
        FROM trips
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

    private const string TripDetails = TripFilter + """
        SELECT t.date, coalesce(v.registration_number, '#' || t.passenger_vehicle_id) AS label,
               t.passenger_count AS passengers
        FROM trips t LEFT JOIN public.passenger_vehicle p ON p.id = t.passenger_vehicle_id
        LEFT JOIN public.vehicle v ON v.id = p.vehicle_id
        WHERE @route IS NOT NULL
        ORDER BY t.date DESC, t.id DESC LIMIT 100
        """;

    private const string BusTrips = TripFilter + """
        SELECT t.passenger_vehicle_id AS id, coalesce(v.registration_number, '#' || t.passenger_vehicle_id) AS label,
               count(*) AS trips
        FROM trips t LEFT JOIN public.passenger_vehicle p ON p.id = t.passenger_vehicle_id
        LEFT JOIN public.vehicle v ON v.id = p.vehicle_id
        WHERE @route IS NOT NULL
        GROUP BY t.passenger_vehicle_id, v.registration_number
        ORDER BY trips DESC, label, id
        """;

    private const string ShipmentFilter = """
        WITH shipments AS (
            SELECT id, date, truck_id FROM public.cargo_transportation
            WHERE date BETWEEN @from AND @to AND (@truck IS NULL OR truck_id = @truck)
        )
        """;

    private const string FreightPositions = ShipmentFilter + """
        , positions AS (
            SELECT p.id, s.id AS shipment_id, s.date, s.truck_id, c.name AS cargo,
                   c.cargo_type_id, p.quantity, p.quantity * c.mass AS mass
            FROM shipments s
            JOIN public.transported_cargo p ON p.cargo_transportation_id = s.id
            JOIN public.cargo c ON c.id = p.cargo_id
            WHERE @cargoType IS NULL OR c.cargo_type_id = @cargoType
        ), matches AS (
            SELECT s.* FROM shipments s
            WHERE @cargoType IS NULL OR EXISTS (SELECT 1 FROM positions p WHERE p.shipment_id = s.id)
        )
        """;

    private const string FreightSummary = FreightPositions + """
        SELECT count(*) AS shipments, count(DISTINCT truck_id) AS trucks,
               (SELECT coalesce(sum(mass), 0) FROM positions) AS mass
        FROM matches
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

    private const string RecentCargo = FreightPositions + """
        SELECT p.date, coalesce(v.registration_number, '#' || p.truck_id) AS truck, p.cargo,
               coalesce(t.name, '#' || p.cargo_type_id) AS type, p.quantity, p.mass
        FROM positions p LEFT JOIN public.cargo_type t ON t.id = p.cargo_type_id
        LEFT JOIN public.truck tr ON tr.id = p.truck_id
        LEFT JOIN public.vehicle v ON v.id = tr.vehicle_id
        ORDER BY p.date DESC, p.id DESC LIMIT 20
        """;

    private const string TruckSummary = ShipmentFilter + """
        SELECT count(*) AS shipments, count(DISTINCT truck_id) AS trucks FROM shipments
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
