using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OJTMISApi.Data.Migrations
{
    /// <summary>
    /// Data fix: some interns' saved Interns.HoursRendered fell behind their
    /// time records (punches recorded before the total was kept up to date).
    /// Recalculate it for every intern the way InternCompletionService does:
    /// the sum of TimeOut - TimeIn over completed punches, never negative,
    /// rounded to 2 decimals. Only totals that differ are changed; statuses
    /// are not touched.
    /// </summary>
    public partial class RecalculateInternHoursRendered : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
WITH totals AS (
    SELECT i.Id,
           ROUND(COALESCE((
               SELECT SUM(CASE WHEN d.TimeOut > d.TimeIn
                               THEN DATEDIFF_BIG(MILLISECOND, d.TimeIn, d.TimeOut)
                               ELSE 0 END)
               FROM DailyTimeRecords d
               WHERE d.InternId = i.Id AND d.TimeOut IS NOT NULL), 0) / 3600000.0, 2) AS Rendered
    FROM Interns i)
UPDATE i
SET i.HoursRendered = t.Rendered
FROM Interns i
JOIN totals t ON t.Id = i.Id
WHERE ABS(i.HoursRendered - t.Rendered) > 0.001;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the recalculated totals are correct data, and the
            // stale values they replaced were not kept.
        }
    }
}
