using System.Net;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Models;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests.Integration
{
    /// <summary>
    /// Department supervisors see and act on their own department only:
    /// interns, applicants and time adjustment requests. Two departments are
    /// seeded (ISDMD and HRMO) with one intern, one applicant and one pending
    /// adjustment each, and a supervisor linked to ISDMD.
    /// </summary>
    public class SupervisorWorkflowTests
    {
        private const string IsdmdOffice = "ISDMD - Information Systems Development";
        private const string HrmoOffice = "HRMO - Human Resource Management";
        private const string Supervisor = "isdmd.chief@coa.test";
        private const string AnaEmail = "ana@student.test";
        private static readonly DateTime Day = new(2026, 12, 8);

        private sealed record Seeded(
            int IsdmdInternId, int HrmoInternId,
            int AnaLogId, int BenLogId,
            int AnaAdjustmentId, int BenAdjustmentId);

        private static async Task<Seeded> SeedAsync(TestApp app)
        {
            var supervisor = await app.CreateUserAsync(Supervisor, UserRoles.Supervisor);
            Seeded? seeded = null;

            await app.WithDbAsync(async db =>
            {
                var isdmd = new InternRequest { OfficeCode = "ISDMD", OfficeName = IsdmdOffice, Count = 3 };
                var hrmo = new InternRequest { OfficeCode = "HRMO", OfficeName = HrmoOffice, Count = 3 };
                db.InternRequests.AddRange(isdmd, hrmo);

                // The signatory record is what ties the supervisor to ISDMD.
                db.Signatories.Add(new Signatory
                {
                    UserId = supervisor.Id,
                    Name = "ISDMD Chief",
                    Position = "Division Chief",
                    Department = "ISDMD",
                    Email = Supervisor
                });
                await db.SaveChangesAsync();

                var ana = Intern("Ana Isdmd", AnaEmail, isdmd);
                var ben = Intern("Ben Hrmo", "ben@student.test", hrmo);
                db.Interns.AddRange(ana, ben);
                db.Applicants.AddRange(
                    Applicant("APP-0001", "Carla", "Isdmd", IsdmdOffice),
                    Applicant("APP-0002", "Dan", "Hrmo", HrmoOffice));
                await db.SaveChangesAsync();

                var anaLog = MorningLog(ana);
                var benLog = MorningLog(ben);
                db.DailyTimeRecords.AddRange(anaLog, benLog);
                await db.SaveChangesAsync();

                var anaRequest = Adjustment(ana, anaLog);
                var benRequest = Adjustment(ben, benLog);
                db.AttendanceAdjustmentRequests.AddRange(anaRequest, benRequest);
                await db.SaveChangesAsync();

                seeded = new Seeded(ana.Id, ben.Id, anaLog.Id, benLog.Id, anaRequest.Id, benRequest.Id);
            });

            return seeded!;
        }

        private static Intern Intern(string name, string email, InternRequest request) => new()
        {
            FullName = name,
            FirstName = name.Split(' ')[0],
            LastName = name.Split(' ')[1],
            Email = email,
            Status = "Hired",
            RequestId = request.Id,
            ApplicantOffice = request.OfficeName,
            RequiredHours = 486,
            StartDate = Day.AddDays(-7),
            EndDate = Day.AddDays(60)
        };

        private static Applicant Applicant(string no, string first, string last, string office) => new()
        {
            ApplicantNo = no,
            FirstName = first,
            LastName = last,
            Email = $"{first.ToLower()}@student.test",
            ApplicantOffice = office
        };

        private static DailyTimeRecord MorningLog(Intern intern) => new()
        {
            InternId = intern.Id,
            InternName = intern.FullName,
            InternEmail = intern.Email,
            Date = Day,
            ShiftType = AttendanceShift.Morning,
            TimeIn = Day.AddHours(8),
            TimeOut = Day.AddHours(11)
        };

        private static AttendanceAdjustmentRequest Adjustment(Intern intern, DailyTimeRecord log) => new()
        {
            InternId = intern.Id,
            AttendanceLogId = log.Id,
            TargetField = AttendanceAdjustmentField.MorningOut,
            RequestedTime = Day.AddHours(12),
            Reason = "Forgot to scan out.",
            Status = AttendanceAdjustmentStatus.Pending
        };

        private static List<string> Names(System.Text.Json.JsonElement rows, string property) =>
            rows.EnumerateArray().Select(r => r.GetProperty(property).GetString()!).ToList();

        [Fact]
        public async Task Supervisor_sees_only_their_departments_interns_and_applicants()
        {
            using var app = new TestApp();
            await SeedAsync(app);
            using var supervisor = await app.ClientForAsync(Supervisor);

            var department = await (await supervisor.GetAsync("/api/supervisor/department")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal("ISDMD", department.GetProperty("department").GetString());

            var interns = await (await supervisor.GetAsync("/api/supervisor/interns")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(new[] { "Ana Isdmd" }, Names(interns, "fullName"));

            var applicants = await (await supervisor.GetAsync("/api/supervisor/applicants")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(new[] { "Isdmd" }, Names(applicants, "lastName"));

            var adjustments = await (await supervisor.GetAsync("/api/supervisor/time-adjustments")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(new[] { "Ana Isdmd" }, Names(adjustments, "internName"));
        }

        [Fact]
        public async Task A_search_cannot_reach_outside_the_department()
        {
            using var app = new TestApp();
            await SeedAsync(app);
            using var supervisor = await app.ClientForAsync(Supervisor);

            var interns = await (await supervisor.GetAsync("/api/supervisor/interns?search=ben")).ExpectAsync(HttpStatusCode.OK);
            var applicants = await (await supervisor.GetAsync("/api/supervisor/applicants?search=dan")).ExpectAsync(HttpStatusCode.OK);

            Assert.Empty(interns.EnumerateArray());
            Assert.Empty(applicants.EnumerateArray());
        }

        [Fact]
        public async Task Supervisor_without_a_department_is_refused()
        {
            using var app = new TestApp();
            await SeedAsync(app);
            await app.CreateUserAsync("nodept@coa.test", UserRoles.Supervisor, office: null);
            using var supervisor = await app.ClientForAsync("nodept@coa.test");

            await (await supervisor.GetAsync("/api/supervisor/interns")).ExpectAsync(HttpStatusCode.Forbidden);
            await (await supervisor.GetAsync("/api/supervisor/time-adjustments")).ExpectAsync(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task Supervisor_approves_their_interns_adjustment_and_the_log_changes()
        {
            using var app = new TestApp();
            var seeded = await SeedAsync(app);
            var anaUser = await app.CreateUserAsync(AnaEmail, UserRoles.Intern);
            using var supervisor = await app.ClientForAsync(Supervisor);

            var url = $"/api/supervisor/time-adjustments/{seeded.AnaAdjustmentId}/review";
            await (await supervisor.PostJsonAsync(url, new { decision = "Approve" })).ExpectAsync(HttpStatusCode.OK);

            var (request, log) = await app.QueryDbAsync(async db => (
                await db.AttendanceAdjustmentRequests.SingleAsync(r => r.Id == seeded.AnaAdjustmentId),
                await db.DailyTimeRecords.SingleAsync(l => l.Id == seeded.AnaLogId)));
            Assert.Equal(AttendanceAdjustmentStatus.Approved, request.Status);
            Assert.NotNull(request.ApproverSignatoryId);
            Assert.Equal(Day.AddHours(12), log.TimeOut);

            // The intern's account hears about it, and a second review is refused.
            var anaNotified = await app.QueryDbAsync(db =>
                db.Notifications.AnyAsync(n => n.UserId == anaUser.Id && n.Title == "Time adjustment approved"));
            Assert.True(anaNotified);
            await (await supervisor.PostJsonAsync(url, new { decision = "Reject" })).ExpectAsync(HttpStatusCode.Conflict);
        }

        [Fact]
        public async Task Supervisor_cannot_review_another_departments_request()
        {
            using var app = new TestApp();
            var seeded = await SeedAsync(app);
            using var supervisor = await app.ClientForAsync(Supervisor);

            // Reported as not found, so the request's existence is not revealed.
            await (await supervisor.PostJsonAsync(
                    $"/api/supervisor/time-adjustments/{seeded.BenAdjustmentId}/review",
                    new { decision = "Approve" }))
                .ExpectAsync(HttpStatusCode.NotFound);

            var (request, log) = await app.QueryDbAsync(async db => (
                await db.AttendanceAdjustmentRequests.SingleAsync(r => r.Id == seeded.BenAdjustmentId),
                await db.DailyTimeRecords.SingleAsync(l => l.Id == seeded.BenLogId)));
            Assert.Equal(AttendanceAdjustmentStatus.Pending, request.Status);
            Assert.Equal(Day.AddHours(11), log.TimeOut);
        }

        [Fact]
        public async Task HR_can_review_any_departments_request()
        {
            using var app = new TestApp();
            var seeded = await SeedAsync(app);
            using var hr = await app.AdminClientAsync();

            await (await hr.PostAsync($"/api/HR/AttendanceRequests/Reject/{seeded.BenAdjustmentId}", null))
                .ExpectAsync(HttpStatusCode.OK);

            var status = await app.QueryDbAsync(async db =>
                (await db.AttendanceAdjustmentRequests.SingleAsync(r => r.Id == seeded.BenAdjustmentId)).Status);
            Assert.Equal(AttendanceAdjustmentStatus.Rejected, status);
        }

        [Fact]
        public async Task An_interns_new_request_reaches_their_supervisor_only()
        {
            using var app = new TestApp();
            var seeded = await SeedAsync(app);
            await app.CreateUserAsync(AnaEmail, UserRoles.Intern);
            using var ana = await app.ClientForAsync(AnaEmail);

            // Clear the seeded pending request for this log so a new one can be filed.
            await app.WithDbAsync(async db =>
                db.AttendanceAdjustmentRequests.Remove(
                    await db.AttendanceAdjustmentRequests.SingleAsync(r => r.Id == seeded.AnaAdjustmentId)));

            await (await ana.PostJsonAsync("/api/Attendance/RequestAdjustment", new
            {
                attendanceLogId = seeded.AnaLogId,
                targetField = AttendanceAdjustmentField.MorningOut,
                requestedTime = "11:45",
                reason = "Scanner was offline."
            })).ExpectAsync(HttpStatusCode.Created);

            // An intern cannot file against someone else's log.
            await (await ana.PostJsonAsync("/api/Attendance/RequestAdjustment", new
            {
                attendanceLogId = seeded.BenLogId,
                targetField = AttendanceAdjustmentField.MorningOut,
                requestedTime = "11:45",
                reason = "Not mine."
            })).ExpectAsync(HttpStatusCode.NotFound);

            var supervisorId = await app.QueryDbAsync(async db => (await db.Users.SingleAsync(u => u.Email == Supervisor)).Id);
            Assert.True(await app.QueryDbAsync(db => db.Notifications.AnyAsync(n =>
                n.UserId == supervisorId && n.Title == "Time adjustment pending review")));

            using var supervisor = await app.ClientForAsync(Supervisor);
            var pending = await (await supervisor.GetAsync("/api/supervisor/time-adjustments")).ExpectAsync(HttpStatusCode.OK);
            var mine = Assert.Single(pending.EnumerateArray());
            Assert.Equal("Scanner was offline.", mine.GetProperty("reason").GetString());
        }
    }
}
