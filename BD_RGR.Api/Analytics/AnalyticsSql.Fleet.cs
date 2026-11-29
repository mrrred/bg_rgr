namespace BD_RGR.Api.Analytics;

internal static partial class AnalyticsSql
{
    private const string VehicleCategories = """
        SELECT v.id, v.registration_number AS label, v.garage_id AS "garageId", v.status,
               CASE WHEN num_nonnulls(p.id, t.id, a.id) <> 1 THEN 'unknown'
                    WHEN p.id IS NOT NULL THEN 'passenger' WHEN t.id IS NOT NULL THEN 'freight'
                    ELSE 'auxiliary' END AS category
        FROM public.vehicle v
        LEFT JOIN public.passenger_vehicle p ON p.vehicle_id = v.id
        LEFT JOIN public.truck t ON t.vehicle_id = v.id
        LEFT JOIN public.auxiliary_vehicle a ON a.vehicle_id = v.id
        WHERE (@garage IS NULL OR v.garage_id = @garage)
        """;

    private const string FleetFilter = "WITH candidates AS (" + VehicleCategories + """
          AND (@status IS NULL OR v.status = CAST(@status AS public.vehicle_status))
        ), scoped AS (
            SELECT * FROM candidates WHERE @category IS NULL OR category = @category
        )
        """;

    private const string FleetStatuses = FleetFilter + """
        SELECT status::text AS status, count(*) AS count, sum(count(*)) OVER ()::bigint AS total
        FROM scoped GROUP BY scoped.status ORDER BY scoped.status
        """;

    private const string FleetGarages = FleetFilter + """
        SELECT coalesce(nullif(concat_ws(' · ', g.number, g.name), ''), '#' || s."garageId") AS label,
               s.status::text AS status, count(*) AS count
        FROM scoped s LEFT JOIN public.garage g ON g.id = s."garageId"
        GROUP BY s."garageId", g.number, g.name, s.status ORDER BY label, s.status
        """;

    private const string FleetVehicles = FleetFilter + """
        SELECT s.id, s.label, coalesce(nullif(concat_ws(' · ', g.number, g.name), ''), '#' || s."garageId") AS garage,
               s.category, s.status::text AS status
        FROM scoped s LEFT JOIN public.garage g ON g.id = s."garageId"
        ORDER BY s.label, s.id LIMIT 100
        """;

    private const string MileageFilter = "WITH candidates AS (" + VehicleCategories + """
        ), scoped AS (
            SELECT * FROM candidates WHERE @category IS NULL OR category = @category
        )
        """;

    private const string MileageVehicles = MileageFilter + """
        SELECT id, label, "garageId", category FROM scoped ORDER BY label, id
        """;

    private const string CurrentVehicle = """
        , selected AS (
            SELECT * FROM scoped ORDER BY (id IS NOT DISTINCT FROM @vehicle) DESC, label, id LIMIT 1
        )
        """;

    // The per-vehicle date constraint also supports index scans in both directions.
    private const string MileageBounds = """
        , bounds AS (
            SELECT v.id, v.label, coalesce(a.reading_date, inside.reading_date) AS "startReading",
                   z.reading_date AS "endReading",
                   CASE WHEN coalesce(a.reading_date, inside.reading_date) < z.reading_date
                        THEN z.mileage - coalesce(a.mileage, inside.mileage) END AS distance
            FROM mileage_scope v
            LEFT JOIN LATERAL (
                SELECT m.reading_date, m.mileage FROM public.vehicle_mileage_log m
                WHERE m.vehicle_id = v.id AND m.reading_date <= @from
                ORDER BY m.reading_date DESC LIMIT 1
            ) a ON true
            LEFT JOIN LATERAL (
                SELECT m.reading_date, m.mileage FROM public.vehicle_mileage_log m
                WHERE a.reading_date IS NULL AND m.vehicle_id = v.id AND m.reading_date BETWEEN @from AND @to
                ORDER BY m.reading_date LIMIT 1
            ) inside ON true
            LEFT JOIN LATERAL (
                SELECT m.reading_date, m.mileage FROM public.vehicle_mileage_log m
                WHERE m.vehicle_id = v.id AND m.reading_date <= @to
                ORDER BY m.reading_date DESC LIMIT 1
            ) z ON true
        )
        """;

    private const string MileageRanking = MileageFilter + ", mileage_scope AS (SELECT * FROM scoped)" + MileageBounds + """
        SELECT * FROM bounds ORDER BY distance DESC NULLS LAST, label, id
        """;

    private const string MileageSummary = MileageFilter + CurrentVehicle +
        ", mileage_scope AS (SELECT * FROM selected)" + MileageBounds + """
        SELECT b.*, (SELECT count(*) FROM public.vehicle_mileage_log m
                     WHERE m.vehicle_id = b.id AND m.reading_date BETWEEN @from AND @to) AS readings
        FROM bounds b
        """;

    private const string Odometer = MileageFilter + CurrentVehicle + """
        , points AS (
            SELECT m.reading_date AS date, m.mileage FROM public.vehicle_mileage_log m
            JOIN selected v ON v.id = m.vehicle_id WHERE m.reading_date BETWEEN @from AND @to
            UNION ALL
            (SELECT m.reading_date, m.mileage FROM public.vehicle_mileage_log m
             JOIN selected v ON v.id = m.vehicle_id WHERE m.reading_date < @from
             ORDER BY m.reading_date DESC LIMIT 1)
        ), numbered AS (
            SELECT *, row_number() OVER (ORDER BY date) AS n, count(*) OVER () AS total FROM points
        )
        SELECT date, mileage FROM numbered
        WHERE n = 1 OR n = total OR (n - 1) % greatest(1, (total + 597) / 598) = 0
        ORDER BY date
        """;
}
