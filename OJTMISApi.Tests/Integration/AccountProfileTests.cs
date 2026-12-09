using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Models;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests.Integration
{
    /// <summary>
    /// Account settings: each role sees its full details, contact details change
    /// right away, important details wait for HR approval, and every change is
    /// written to the activity log with its old and new value.
    /// </summary>
    public class AccountProfileTests
    {
        private const string InternEmail = "ana@student.test";
        private const string SupervisorEmail = "chief@coa.test";
        private const string IsdmdOffice = "ISDMD - Information Systems Development";

        private static async Task<int> SeedInternAsync(TestApp app)
        {
            await app.CreateUserAsync(InternEmail, UserRoles.Intern);
            var id = 0;
            await app.WithDbAsync(async db =>
            {
                db.Schools.AddRange(
                    new School { Name = "Test University", Address = "Manila" },
                    new School { Name = "Other College", Address = "Quezon City" });

                var intern = new Intern
                {
                    ApplicantNo = "2026-001",
                    FirstName = "Ana",
                    MiddleName = "Reyes",
                    LastName = "Santos",
                    FullName = "Santos, Ana Reyes",
                    Email = InternEmail,
                    ContactNumber = "09170000000",
                    HouseAddress = "1 Old Street",
                    School = "Test University",
                    SchoolName = "Test University",
                    EducationLevel = "BSIT",
                    Program = "College",
                    CoordName = "Prof. Cruz",
                    GuardianName = "Maria Santos",
                    GuardianContact = "09171111111",
                    ApplicantOffice = IsdmdOffice,
                    RequiredHours = 486,
                    Status = "Hired"
                };
                db.Interns.Add(intern);
                await db.SaveChangesAsync();
                id = intern.Id;
            });
            return id;
        }

        private static object InternForm(JsonElement profile, Action<Dictionary<string, string?>> change)
        {
            var values = profile.GetProperty("values").EnumerateObject()
                .ToDictionary(p => p.Name, p => (string?)p.Value.GetString());
            change(values);
            return values;
        }

        private static Task<List<ActivityLog>> LogsAsync(TestApp app, string action) =>
            app.QueryDbAsync(db => db.ActivityLogs.Where(l => l.Action == action).ToListAsync());

        [Fact]
        public async Task Intern_profile_shows_everything_filled_in_as_an_applicant()
        {
            using var app = new TestApp();
            await SeedInternAsync(app);
            using var intern = await app.ClientForAsync(InternEmail);

            var profile = await (await intern.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);
            var values = profile.GetProperty("values");

            Assert.Equal("Reyes", values.GetProperty("middleName").GetString());
            Assert.Equal("1 Old Street", values.GetProperty("houseAddress").GetString());
            Assert.Equal("Test University", values.GetProperty("schoolName").GetString());
            Assert.Equal("Prof. Cruz", values.GetProperty("coordName").GetString());
            Assert.Equal("Maria Santos", values.GetProperty("guardianName").GetString());
            Assert.Equal(IsdmdOffice, profile.GetProperty("intern").GetProperty("office").GetString());
            Assert.Equal("2026-001", profile.GetProperty("intern").GetProperty("applicantNo").GetString());

            var approval = profile.GetProperty("approvalFields").EnumerateArray().Select(e => e.GetString()).ToList();
            Assert.Contains("lastName", approval);
            Assert.Contains("schoolName", approval);
            Assert.DoesNotContain("contactNumber", approval);
        }

        [Fact]
        public async Task Intern_assigned_office_comes_from_the_intern_request_they_were_hired_under()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            var supervisor = await app.CreateUserAsync("hrmo.chief@coa.test", UserRoles.Supervisor,
                office: "HRMO - Recruitment and Selection Division");
            await app.WithDbAsync(async db =>
            {
                var signatory = new Signatory
                {
                    UserId = supervisor.Id, Name = "HRMO Chief", Position = "Chief",
                    Department = "HRMO", Email = "hrmo.chief@coa.test"
                };
                db.Signatories.Add(signatory);
                await db.SaveChangesAsync();

                var request = new InternRequest
                {
                    OfficeCode = "HRMO", OfficeName = "HRMO - Human Resource Management", Count = 2,
                    SignatoryId = signatory.Id
                };
                db.InternRequests.Add(request);
                await db.SaveChangesAsync();

                // The copied office is blank (or out of date); the request is the source.
                var intern = await db.Interns.SingleAsync(i => i.Id == internId);
                intern.RequestId = request.Id;
                intern.ApplicantOffice = string.Empty;
            });
            using var client = await app.ClientForAsync(InternEmail);

            var profile = await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            var record = profile.GetProperty("intern");
            Assert.Equal("HRMO - Human Resource Management", record.GetProperty("department").GetString());
            Assert.Equal("HRMO - Recruitment and Selection Division", record.GetProperty("office").GetString());
            Assert.Equal("HRMO - Recruitment and Selection Division", profile.GetProperty("office").GetString());
        }

        [Fact]
        public async Task Intern_office_assignment_is_found_through_the_applicant_when_the_intern_has_no_request_link()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            await app.WithDbAsync(async db =>
            {
                var request = new InternRequest { OfficeCode = "BUDGET", OfficeName = "Budget", Count = 3 };
                db.InternRequests.Add(request);
                var applicant = new Applicant
                {
                    ApplicantNo = "2026-001", FirstName = "Ana", LastName = "Santos", Email = InternEmail,
                    Hired = true, Accepted = true, ActionDate = new DateTime(2026, 11, 3)
                };
                db.Applicants.Add(applicant);
                await db.SaveChangesAsync();
                applicant.RequestNo = request.Id;

                // Hired before the intern record kept the request link or office.
                var intern = await db.Interns.SingleAsync(i => i.Id == internId);
                intern.ApplicantId = applicant.Id;
                intern.RequestId = null;
                intern.ApplicantOffice = string.Empty;
            });
            using var client = await app.ClientForAsync(InternEmail);

            var profile = await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            Assert.Equal(3, profile.GetProperty("version").GetInt32());
            var record = profile.GetProperty("intern");
            Assert.Equal("Budget", record.GetProperty("department").GetString());
            Assert.Equal("Budget", record.GetProperty("office").GetString());
            Assert.NotEqual(JsonValueKind.Null, record.GetProperty("actionDate").ValueKind);
        }

        [Fact]
        public async Task Intern_office_is_the_department_when_the_request_has_no_supervisor()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            await app.WithDbAsync(async db =>
            {
                var request = new InternRequest { OfficeCode = "ITO", OfficeName = "ITO - Information Technology Office", Count = 1 };
                db.InternRequests.Add(request);
                await db.SaveChangesAsync();
                (await db.Interns.SingleAsync(i => i.Id == internId)).RequestId = request.Id;
            });
            using var client = await app.ClientForAsync(InternEmail);

            var record = (await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK)).GetProperty("intern");

            Assert.Equal("ITO - Information Technology Office", record.GetProperty("department").GetString());
            Assert.Equal("ITO - Information Technology Office", record.GetProperty("office").GetString());
        }

        [Fact]
        public async Task Intern_hours_rendered_are_added_up_from_the_time_records()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            var day = new DateTime(2026, 12, 7);
            await app.WithDbAsync(db =>
            {
                // The stored total was never refreshed (0), but two punches are complete
                // and one is still open (no time out yet).
                db.DailyTimeRecords.AddRange(
                    new DailyTimeRecord
                    {
                        InternId = internId, InternName = "Santos, Ana Reyes", InternEmail = InternEmail, Date = day,
                        ShiftType = AttendanceShift.Morning, TimeIn = day.AddHours(8), TimeOut = day.AddHours(12)
                    },
                    new DailyTimeRecord
                    {
                        InternId = internId, InternName = "Santos, Ana Reyes", InternEmail = InternEmail, Date = day,
                        ShiftType = AttendanceShift.Afternoon, TimeIn = day.AddHours(13), TimeOut = day.AddHours(16.5)
                    },
                    new DailyTimeRecord
                    {
                        InternId = internId, InternName = "Santos, Ana Reyes", InternEmail = InternEmail, Date = day.AddDays(1),
                        ShiftType = AttendanceShift.Morning, TimeIn = day.AddDays(1).AddHours(8)
                    });
                return Task.CompletedTask;
            });
            using var client = await app.ClientForAsync(InternEmail);

            var record = (await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK)).GetProperty("intern");

            Assert.Equal(7.5, record.GetProperty("hoursRendered").GetDouble());
        }

        [Fact]
        public async Task Intern_contact_details_change_right_away_and_are_logged()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            using var intern = await app.ClientForAsync(InternEmail);
            var profile = await (await intern.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            var saved = await (await intern.PutAsJsonAsync("/api/account/profile",
                    InternForm(profile, v => v["houseAddress"] = "2 New Street")))
                .ExpectAsync(HttpStatusCode.OK);

            Assert.Equal(JsonValueKind.Null, saved.GetProperty("pendingRequest").ValueKind);
            var stored = await app.QueryDbAsync(db => db.Interns.SingleAsync(i => i.Id == internId));
            Assert.Equal("2 New Street", stored.HouseAddress);

            var log = Assert.Single(await LogsAsync(app, "Updated account profile"));
            Assert.Contains("House Address: \"1 Old Street\" → \"2 New Street\"", log.Details);
        }

        [Fact]
        public async Task Intern_name_and_school_changes_wait_for_HR_and_apply_on_approval()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            using var intern = await app.ClientForAsync(InternEmail);
            var profile = await (await intern.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            var saved = await (await intern.PutAsJsonAsync("/api/account/profile", InternForm(profile, v =>
            {
                v["lastName"] = "Dela Cruz";
                v["schoolName"] = "Other College";
                v["contactNumber"] = "09179999999";
            }))).ExpectAsync(HttpStatusCode.OK);

            // Contact number is saved; the name and school are not, yet.
            var pending = saved.GetProperty("pendingRequest");
            Assert.Equal(2, pending.GetProperty("changes").GetArrayLength());
            var before = await app.QueryDbAsync(db => db.Interns.SingleAsync(i => i.Id == internId));
            Assert.Equal("Santos", before.LastName);
            Assert.Equal("Test University", before.SchoolName);
            Assert.Equal("09179999999", before.ContactNumber);
            Assert.Single(await LogsAsync(app, "Requested a profile change"));

            // HR is told about it.
            var adminId = await app.QueryDbAsync(db => db.Users.Where(u => u.Email == TestApp.AdminEmail).Select(u => u.Id).SingleAsync());
            Assert.True(await app.QueryDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == adminId && n.Title == "Profile change needs approval")));

            using var admin = await app.AdminClientAsync();
            var list = await (await admin.GetAsync("/api/admin/profile-changes?status=Pending&page=1")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(1, list.GetProperty("total").GetInt32());

            var id = pending.GetProperty("id").GetInt32();
            await (await admin.PostAsync($"/api/admin/profile-changes/{id}/approve", null)).ExpectAsync(HttpStatusCode.OK);

            var after = await app.QueryDbAsync(db => db.Interns.SingleAsync(i => i.Id == internId));
            Assert.Equal("Dela Cruz", after.LastName);
            Assert.Equal("Dela Cruz, Ana Reyes", after.FullName);
            Assert.Equal("Other College", after.SchoolName);
            Assert.Equal("Other College", after.School);

            var user = await app.QueryDbAsync(db => db.Users.SingleAsync(u => u.Email == InternEmail));
            Assert.Equal("Dela Cruz", user.LastName);

            var log = Assert.Single(await LogsAsync(app, "Approved a profile change"));
            Assert.Contains("Last Name: \"Santos\" → \"Dela Cruz\"", log.Details);
            Assert.Equal("HR", log.Category);
        }

        [Fact]
        public async Task Approved_email_change_keeps_the_intern_portal_linked()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            using var intern = await app.ClientForAsync(InternEmail);
            var profile = await (await intern.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            var saved = await (await intern.PutAsJsonAsync("/api/account/profile",
                    InternForm(profile, v => v["email"] = "ana.new@student.test")))
                .ExpectAsync(HttpStatusCode.OK);
            var id = saved.GetProperty("pendingRequest").GetProperty("id").GetInt32();

            using var admin = await app.AdminClientAsync();
            await (await admin.PostAsync($"/api/admin/profile-changes/{id}/approve", null)).ExpectAsync(HttpStatusCode.OK);

            var stored = await app.QueryDbAsync(db => db.Interns.SingleAsync(i => i.Id == internId));
            Assert.Equal("ana.new@student.test", stored.Email);

            // The same session still reaches the portal: claims are refreshed per request.
            await (await intern.GetAsync("/api/intern/portal")).ExpectAsync(HttpStatusCode.OK);
        }

        [Fact]
        public async Task Intern_cannot_change_the_office_assigned_at_hiring()
        {
            using var app = new TestApp();
            var internId = await SeedInternAsync(app);
            using var intern = await app.ClientForAsync(InternEmail);
            var profile = await (await intern.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            var saved = await (await intern.PutAsJsonAsync("/api/account/profile",
                    InternForm(profile, v => v["office"] = "HRMO")))
                .ExpectAsync(HttpStatusCode.OK);

            Assert.Equal(JsonValueKind.Null, saved.GetProperty("pendingRequest").ValueKind);
            var stored = await app.QueryDbAsync(db => db.Interns.SingleAsync(i => i.Id == internId));
            Assert.Equal(IsdmdOffice, stored.ApplicantOffice);
        }

        [Fact]
        public async Task Supervisor_position_change_is_rejected_by_HR_and_nothing_changes()
        {
            using var app = new TestApp();
            var supervisor = await app.CreateUserAsync(SupervisorEmail, UserRoles.Supervisor, office: "ISDMD");
            await app.WithDbAsync(db =>
            {
                db.Signatories.Add(new Signatory
                {
                    UserId = supervisor.Id, Name = "Chief", Position = "Division Chief",
                    Department = "ISDMD", Email = SupervisorEmail
                });
                return Task.CompletedTask;
            });
            using var client = await app.ClientForAsync(SupervisorEmail);

            var profile = await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal("Division Chief", profile.GetProperty("position").GetString());
            Assert.Equal("ISDMD", profile.GetProperty("office").GetString());

            var saved = await (await client.PutAsJsonAsync("/api/account/profile", new
            {
                firstName = supervisor.FirstName,
                lastName = supervisor.LastName,
                email = SupervisorEmail,
                office = "ISDMD",
                position = "Director"
            })).ExpectAsync(HttpStatusCode.OK);
            var id = saved.GetProperty("pendingRequest").GetProperty("id").GetInt32();

            using var admin = await app.AdminClientAsync();
            await (await admin.PostJsonAsync($"/api/admin/profile-changes/{id}/reject", new { reason = "Not yet promoted." }))
                .ExpectAsync(HttpStatusCode.OK);

            var signatory = await app.QueryDbAsync(db => db.Signatories.SingleAsync(s => s.UserId == supervisor.Id));
            Assert.Equal("Division Chief", signatory.Position);
            var user = await app.QueryDbAsync(db => db.Users.SingleAsync(u => u.Id == supervisor.Id));
            Assert.Null(user.Position);

            var log = Assert.Single(await LogsAsync(app, "Rejected a profile change"));
            Assert.Contains("Not yet promoted.", log.Details);

            var after = await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal("Rejected", after.GetProperty("latestReview").GetProperty("status").GetString());

            // A decided request cannot be decided again.
            await (await admin.PostAsync($"/api/admin/profile-changes/{id}/approve", null)).ExpectAsync(HttpStatusCode.Conflict);
        }

        [Fact]
        public async Task A_second_request_replaces_the_first_and_keeps_its_fields()
        {
            using var app = new TestApp();
            var supervisor = await app.CreateUserAsync(SupervisorEmail, UserRoles.Supervisor, office: "ISDMD");
            using var client = await app.ClientForAsync(SupervisorEmail);

            object Form(string office, string position) => new
            {
                firstName = supervisor.FirstName, lastName = supervisor.LastName,
                email = SupervisorEmail, office, position
            };

            await (await client.PutAsJsonAsync("/api/account/profile", Form("ISDMD", "Director"))).ExpectAsync(HttpStatusCode.OK);
            var second = await (await client.PutAsJsonAsync("/api/account/profile", Form("HRMO", ""))).ExpectAsync(HttpStatusCode.OK);

            var changes = second.GetProperty("pendingRequest").GetProperty("changes").EnumerateArray()
                .ToDictionary(c => c.GetProperty("field").GetString()!, c => c.GetProperty("newValue").GetString());
            Assert.Equal("HRMO", changes["office"]);
            Assert.Equal("Director", changes["position"]);

            var statuses = await app.QueryDbAsync(db => db.ProfileChangeRequests.OrderBy(r => r.Id).Select(r => r.Status).ToListAsync());
            Assert.Equal(new[] { ProfileChangeStatus.Cancelled, ProfileChangeStatus.Pending }, statuses);
        }

        [Fact]
        public async Task HR_admin_changes_to_their_own_profile_apply_right_away()
        {
            using var app = new TestApp();
            using var admin = await app.AdminClientAsync();
            var profile = await (await admin.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            var saved = await (await admin.PutAsJsonAsync("/api/account/profile", new
            {
                firstName = profile.GetProperty("firstName").GetString(),
                lastName = profile.GetProperty("lastName").GetString(),
                email = TestApp.AdminEmail,
                office = "HRMO - Human Resource Management",
                position = "HR Officer III"
            })).ExpectAsync(HttpStatusCode.OK);

            Assert.Equal(JsonValueKind.Null, saved.GetProperty("pendingRequest").ValueKind);
            Assert.Equal("HR Officer III", saved.GetProperty("position").GetString());
            var log = Assert.Single(await LogsAsync(app, "Updated account profile"));
            Assert.Contains("Position: (blank) → \"HR Officer III\"", log.Details);
        }

        [Fact]
        public async Task HR_edit_in_User_Management_is_logged_field_by_field_and_reaches_the_signatory()
        {
            using var app = new TestApp();
            var supervisor = await app.CreateUserAsync(SupervisorEmail, UserRoles.Supervisor, office: "ISDMD");
            await app.WithDbAsync(db =>
            {
                db.Signatories.Add(new Signatory
                {
                    UserId = supervisor.Id, Name = "Chief", Position = "Division Chief",
                    Department = "ISDMD", Email = SupervisorEmail
                });
                return Task.CompletedTask;
            });
            using var admin = await app.AdminClientAsync();

            var updated = await (await admin.PutAsJsonAsync($"/api/admin/users/{supervisor.Id}", new
            {
                firstName = supervisor.FirstName,
                lastName = supervisor.LastName,
                email = SupervisorEmail,
                office = "ISDMD",
                position = "Director",
                role = UserRoles.Supervisor
            })).ExpectAsync(HttpStatusCode.OK);

            Assert.Equal("Director", updated.GetProperty("position").GetString());
            var signatory = await app.QueryDbAsync(db => db.Signatories.SingleAsync(s => s.UserId == supervisor.Id));
            Assert.Equal("Director", signatory.Position);

            var log = Assert.Single(await LogsAsync(app, "Updated a user account"));
            Assert.Contains("Position: \"Division Chief\" → \"Director\"", log.Details);
            // The middleware does not add a second, vaguer row for the same edit.
            Assert.Empty(await LogsAsync(app, "Updated a user profile"));
        }
    }
}
