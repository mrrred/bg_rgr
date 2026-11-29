namespace BD_RGR.Api.Analytics;

internal static partial class AnalyticsSql
{
    private const string RepairFilter = """
        WITH repairs AS (
            SELECT id, date, cost, vehicle_id FROM public.repair
            WHERE date BETWEEN @from AND @to
              AND (@vehicle IS NULL OR vehicle_id = @vehicle)
              AND (@brigade IS NULL OR brigade_id = @brigade)
        )
        """;

    private const string RepairSummary = RepairFilter + """
        SELECT count(*) AS repairs, coalesce(sum(cost), 0) AS cost, avg(cost) AS average FROM repairs
        """;

    private const string RepairMonths = RepairFilter + """
        SELECT date_trunc('month', date::timestamp)::date AS date, count(*) AS repairs, sum(cost) AS cost
        FROM repairs GROUP BY 1 ORDER BY 1
        """;

    private const string RepairsByVehicle = RepairFilter + """
        SELECT r.vehicle_id AS id, coalesce(v.registration_number, '#' || r.vehicle_id) AS label, sum(r.cost) AS cost
        FROM repairs r LEFT JOIN public.vehicle v ON v.id = r.vehicle_id
        GROUP BY r.vehicle_id, v.registration_number ORDER BY cost DESC, label, id
        """;

    private const string TeamFilter = """
        WITH candidates AS (
            SELECT id, brigade_id, work_volume FROM public.repair
            WHERE date BETWEEN @from AND @to AND (@brigade IS NULL OR brigade_id = @brigade)
        ), operations AS (
            SELECT o.repair_id, o.component_id, o.operation_type
            FROM public.component_operation o JOIN candidates r ON r.id = o.repair_id
            WHERE @component IS NULL OR o.component_id = @component
        ), repairs AS (
            SELECT c.* FROM candidates c
            WHERE @component IS NULL OR EXISTS (SELECT 1 FROM operations o WHERE o.repair_id = c.id)
        )
        """;

    private const string TeamSummary = TeamFilter + """
        SELECT count(*) AS repairs, count(DISTINCT brigade_id) AS brigades,
               (SELECT count(*) FROM operations) AS operations
        FROM repairs
        """;

    private const string RepairBrigades = TeamFilter + """
        SELECT r.brigade_id AS id, coalesce(nullif(concat_ws(' · ', b.number, b.name), ''), '#' || r.brigade_id) AS label,
               count(*) AS repairs, sum(r.work_volume) AS volume
        FROM repairs r LEFT JOIN public.brigade b ON b.id = r.brigade_id
        GROUP BY r.brigade_id, b.number, b.name ORDER BY repairs DESC, label, id
        """;

    private const string OperationsByComponent = TeamFilter + """
        SELECT o.component_id AS id, coalesce(c.name, '#' || o.component_id) AS label,
               operation_type::text AS operation, count(*) AS count
        FROM operations o LEFT JOIN public.component c ON c.id = o.component_id
        GROUP BY o.component_id, c.name, operation_type ORDER BY label, id, operation
        """;

    private const string StaffFilter = """
        WITH records AS (
            SELECT date, hr_event_type, department_id FROM public.employment_record
            WHERE date BETWEEN @from AND @to AND (@department IS NULL OR department_id = @department)
              AND (@event IS NULL OR hr_event_type = CAST(@event AS public.hr_event_type))
        )
        """;

    private const string StaffSummary = StaffFilter + """
        SELECT hr_event_type::text AS event, count(*) AS count FROM records GROUP BY hr_event_type ORDER BY hr_event_type
        """;

    private const string StaffMonths = StaffFilter + """
        SELECT date_trunc('month', date::timestamp)::date AS date, hr_event_type::text AS event, count(*) AS count
        FROM records GROUP BY 1, hr_event_type ORDER BY 1, hr_event_type
        """;

    private const string StaffDepartments = StaffFilter + """
        SELECT r.department_id AS id, coalesce(d.name, '#' || r.department_id) AS label, count(*) AS count
        FROM records r LEFT JOIN public.department d ON d.id = r.department_id
        GROUP BY r.department_id, d.name ORDER BY count DESC, label, id
        """;
}
