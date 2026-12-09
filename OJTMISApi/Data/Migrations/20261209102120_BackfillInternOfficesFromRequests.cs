using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OJTMISApi.Data.Migrations
{
    /// <summary>
    /// Data fix: some interns were hired before the office was copied onto the
    /// intern record, so their office is blank. Fill it in from the intern
    /// request they were hired under (the intern's own link first, then the
    /// one recorded on the applicant), and do the same for the hired applicant.
    /// Only blank offices are touched; nothing is overwritten.
    /// </summary>
    public partial class BackfillInternOfficesFromRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE i
SET i.ApplicantOffice = LTRIM(RTRIM(r.OfficeName))
FROM Interns i
LEFT JOIN Applicants a ON a.Id = i.ApplicantId
JOIN InternRequests r ON r.Id = COALESCE(i.RequestId, a.RequestNo)
WHERE (i.ApplicantOffice IS NULL OR LTRIM(RTRIM(i.ApplicantOffice)) = '')
  AND LTRIM(RTRIM(r.OfficeName)) <> '';");

            migrationBuilder.Sql(@"
UPDATE a
SET a.ApplicantOffice = LTRIM(RTRIM(r.OfficeName))
FROM Applicants a
JOIN InternRequests r ON r.Id = a.RequestNo
WHERE a.Hired = 1
  AND (a.ApplicantOffice IS NULL OR LTRIM(RTRIM(a.ApplicantOffice)) = '')
  AND LTRIM(RTRIM(r.OfficeName)) <> '';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the filled-in offices are correct data, and the
            // blanks they replaced cannot be told apart from them afterwards.
        }
    }
}
