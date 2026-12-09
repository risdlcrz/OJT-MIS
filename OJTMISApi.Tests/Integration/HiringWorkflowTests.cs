using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Models;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests.Integration
{
    /// <summary>
    /// HR's path from an office's intern request to a hired intern who can
    /// sign in: request → applicant → accept → hire → account email →
    /// verify → sign in → intern portal.
    /// </summary>
    public class HiringWorkflowTests
    {
        private const string SchoolName = "Polytechnic University of the Philippines";

        private static async Task SeedSchoolAsync(TestApp app, DateTime? moaExpiry)
        {
            await app.WithDbAsync(db =>
            {
                db.Schools.Add(new School
                {
                    Name = SchoolName,
                    Abbreviation = "PUP",
                    Address = "Sta. Mesa, Manila",
                    MoaStatus = true,
                    MoaExpiry = moaExpiry
                });
                return Task.CompletedTask;
            });
        }

        private static async Task<int> CreateRequestAsync(HttpClient hr, string office, int slots)
        {
            var body = await (await hr.PostJsonAsync("/api/internrequests", new
            {
                officeCode = office,
                officeName = $"{office} - Test Office",
                count = slots
            })).ExpectAsync(HttpStatusCode.Created);
            return body.GetProperty("id").GetInt32();
        }

        private static async Task<JsonElement> CreateApplicantAsync(HttpClient hr, string email)
        {
            return await (await hr.PostJsonAsync("/api/applicants", new
            {
                firstName = "Juan",
                lastName = "Dela Cruz",
                email,
                schoolName = SchoolName,
                program = "BS Information Technology",
                requiredHours = 486
            })).ExpectAsync(HttpStatusCode.Created);
        }

        /// <summary>PUT needs the whole record, so send back what the API gave with the changes applied.</summary>
        private static async Task<HttpResponseMessage> UpdateApplicantAsync(HttpClient hr, JsonElement applicant, Action<Dictionary<string, object?>> change)
        {
            var fields = JsonSerializer.Deserialize<Dictionary<string, object?>>(applicant.GetRawText())!;
            change(fields);
            return await hr.PutAsJsonAsync($"/api/applicants/{applicant.GetProperty("id").GetInt32()}", fields);
        }

        private static Task<HttpResponseMessage> HireAsync(HttpClient hr, int applicantId, int requestId) =>
            hr.PostJsonAsync($"/api/applicants/{applicantId}/hire", new
            {
                requestId,
                hireDate = "2026-12-14",
                durationDays = 60,
                excludeFriday = false
            });

        [Fact]
        public async Task Hiring_an_applicant_creates_the_intern_and_a_working_account()
        {
            using var app = new TestApp();
            await SeedSchoolAsync(app, moaExpiry: DateTime.Today.AddYears(1));
            using var hr = await app.AdminClientAsync();

            var requestId = await CreateRequestAsync(hr, "ISDMD", slots: 2);
            var applicant = await CreateApplicantAsync(hr, "juan@student.test");
            var applicantId = applicant.GetProperty("id").GetInt32();

            await (await UpdateApplicantAsync(hr, applicant, f => f["accepted"] = true)).ExpectAsync(HttpStatusCode.OK);

            var hired = await (await HireAsync(hr, applicantId, requestId)).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal("2026-12-14", hired.GetProperty("startDate").GetString());

            // The intern record, the applicant and the request slot all moved together.
            var (intern, savedApplicant, request) = await app.QueryDbAsync(async db => (
                await db.Interns.SingleAsync(),
                await db.Applicants.SingleAsync(),
                await db.InternRequests.SingleAsync()));
            Assert.Equal("Hired", intern.Status);
            Assert.Equal(requestId, intern.RequestId);
            Assert.Equal("ISDMD - Test Office", intern.ApplicantOffice);
            Assert.Equal(SchoolName, intern.School);
            Assert.True(savedApplicant.Hired);
            Assert.Equal(1, request.Filled);

            // Hired applicants leave the Applicants list but show in the Intern List.
            var list = await (await hr.GetAsync("/api/applicants?view=list&page=1")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(0, list.GetProperty("total").GetInt32());
            var interns = await (await hr.GetAsync("/api/interns?page=1")).ExpectAsync(HttpStatusCode.OK);
            Assert.Equal(1, interns.GetProperty("total").GetInt32());

            // The intern gets an email with a temporary password; they must verify before signing in.
            var activation = app.Mailbox.ActivationFor("juan@student.test");
            using var anonymous = app.CreateClient();

            var early = await anonymous.PostJsonAsync("/api/auth/login",
                new { email = "juan@student.test", password = activation.TemporaryPassword });
            Assert.NotEqual(HttpStatusCode.OK, early.StatusCode);

            await (await anonymous.PostJsonAsync("/api/auth/confirm-email",
                new { email = "juan@student.test", token = activation.ConfirmationToken })).ExpectAsync(HttpStatusCode.OK);

            var login = await (await anonymous.PostJsonAsync("/api/auth/login",
                new { email = "juan@student.test", password = activation.TemporaryPassword })).ExpectAsync(HttpStatusCode.OK);

            using var internClient = app.Bearer(login.GetProperty("token").GetString()!);
            await (await internClient.GetAsync("/api/intern/portal")).ExpectAsync(HttpStatusCode.OK);
            await (await internClient.GetAsync("/api/applicants")).ExpectAsync(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task An_applicant_cannot_be_hired_twice()
        {
            using var app = new TestApp();
            await SeedSchoolAsync(app, moaExpiry: DateTime.Today.AddYears(1));
            using var hr = await app.AdminClientAsync();
            var requestId = await CreateRequestAsync(hr, "ISDMD", slots: 3);
            var applicantId = (await CreateApplicantAsync(hr, "juan@student.test")).GetProperty("id").GetInt32();

            await (await HireAsync(hr, applicantId, requestId)).ExpectAsync(HttpStatusCode.OK);
            await (await HireAsync(hr, applicantId, requestId)).ExpectAsync(HttpStatusCode.Conflict);

            Assert.Equal(1, await app.QueryDbAsync(db => db.Interns.CountAsync()));
            Assert.Equal(1, await app.QueryDbAsync(async db => (await db.InternRequests.SingleAsync()).Filled));
        }

        [Fact]
        public async Task A_full_request_refuses_another_hire()
        {
            using var app = new TestApp();
            await SeedSchoolAsync(app, moaExpiry: DateTime.Today.AddYears(1));
            using var hr = await app.AdminClientAsync();
            var requestId = await CreateRequestAsync(hr, "ISDMD", slots: 1);
            var first = (await CreateApplicantAsync(hr, "first@student.test")).GetProperty("id").GetInt32();
            var second = (await CreateApplicantAsync(hr, "second@student.test")).GetProperty("id").GetInt32();

            await (await HireAsync(hr, first, requestId)).ExpectAsync(HttpStatusCode.OK);
            await (await HireAsync(hr, second, requestId)).ExpectAsync(HttpStatusCode.Conflict);

            Assert.False(await app.QueryDbAsync(async db => (await db.Applicants.SingleAsync(a => a.Id == second)).Hired));
        }

        [Fact]
        public async Task An_expired_MOA_blocks_accepting_and_hiring_and_changes_nothing()
        {
            using var app = new TestApp();
            await SeedSchoolAsync(app, moaExpiry: DateTime.Today.AddDays(-1));
            using var hr = await app.AdminClientAsync();
            var requestId = await CreateRequestAsync(hr, "ISDMD", slots: 2);
            var applicant = await CreateApplicantAsync(hr, "juan@student.test");
            var applicantId = applicant.GetProperty("id").GetInt32();

            var accept = await (await UpdateApplicantAsync(hr, applicant, f => f["accepted"] = true))
                .ExpectAsync(HttpStatusCode.BadRequest);
            Assert.Equal("MOA_EXPIRED", accept.GetProperty("code").GetString());

            var hire = await (await HireAsync(hr, applicantId, requestId)).ExpectAsync(HttpStatusCode.BadRequest);
            Assert.Equal("MOA_EXPIRED", hire.GetProperty("code").GetString());

            Assert.Equal(0, await app.QueryDbAsync(db => db.Interns.CountAsync()));
            Assert.Equal(0, await app.QueryDbAsync(async db => (await db.InternRequests.SingleAsync()).Filled));
            Assert.False(await app.QueryDbAsync(async db => (await db.Applicants.SingleAsync()).Accepted));
            Assert.Empty(app.Mailbox.Activations);
        }
    }
}
