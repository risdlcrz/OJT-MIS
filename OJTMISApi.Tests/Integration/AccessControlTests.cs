using System.Net;
using OJTMISApi.Models;
using OJTMISApi.Services;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests.Integration
{
    /// <summary>Each role reaches its own endpoints and is refused everyone else's.</summary>
    public class AccessControlTests
    {
        [Theory]
        [InlineData("/api/applicants")]
        [InlineData("/api/interns")]
        [InlineData("/api/admin/users")]
        [InlineData("/api/supervisor/interns")]
        [InlineData("/api/intern/portal")]
        [InlineData("/api/account/profile")]
        public async Task Anonymous_callers_are_refused(string url)
        {
            using var app = new TestApp();

            var response = await app.CreateClient().GetAsync(url);

            await response.ExpectAsync(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Seeded_HR_admin_can_sign_in_and_reach_HR_endpoints()
        {
            using var app = new TestApp();

            var login = await app.CreateClient().PostJsonAsync("/api/auth/login",
                new { email = TestApp.AdminEmail, password = TestApp.AdminPassword });
            var body = await login.ExpectAsync(HttpStatusCode.OK);
            using var admin = app.Bearer(body.GetProperty("token").GetString()!);

            await (await admin.GetAsync("/api/applicants")).ExpectAsync(HttpStatusCode.OK);
            await (await admin.GetAsync("/api/interns")).ExpectAsync(HttpStatusCode.OK);
            await (await admin.GetAsync("/api/admin/users")).ExpectAsync(HttpStatusCode.OK);
        }

        [Theory]
        [InlineData(UserRoles.Intern, "/api/applicants")]
        [InlineData(UserRoles.Intern, "/api/interns")]
        [InlineData(UserRoles.Intern, "/api/admin/users")]
        [InlineData(UserRoles.Intern, "/api/supervisor/interns")]
        [InlineData(UserRoles.Supervisor, "/api/applicants")]
        [InlineData(UserRoles.Supervisor, "/api/admin/users")]
        [InlineData(UserRoles.Supervisor, "/api/admin/profile-changes")]
        [InlineData(UserRoles.Intern, "/api/admin/profile-changes")]
        [InlineData(UserRoles.Supervisor, "/api/intern/portal")]
        [InlineData(UserRoles.HRAdmin, "/api/supervisor/interns")]
        [InlineData(UserRoles.HRAdmin, "/api/intern/portal")]
        public async Task Roles_cannot_reach_other_roles_endpoints(string role, string url)
        {
            using var app = new TestApp();
            await app.CreateUserAsync("someone@test.local", role, office: "ISDMD");
            using var client = await app.ClientForAsync("someone@test.local");

            var response = await client.GetAsync(url);

            await response.ExpectAsync(HttpStatusCode.Forbidden);
        }

        [Fact]
        public async Task A_token_stops_working_when_the_password_changes()
        {
            using var app = new TestApp();
            await app.CreateUserAsync("sup@test.local", UserRoles.Supervisor, office: "ISDMD");
            using var client = await app.ClientForAsync("sup@test.local");
            await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.OK);

            // A password change rotates the security stamp the token carries.
            await (await client.PostJsonAsync("/api/account/change-password", new
            {
                currentPassword = "Passw0rd!x",
                newPassword = "N3wPassword!",
                confirmPassword = "N3wPassword!"
            })).ExpectAsync(HttpStatusCode.OK);

            await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task A_token_for_an_unverified_account_is_refused()
        {
            using var app = new TestApp();
            await app.CreateUserAsync("new@test.local", UserRoles.Intern, emailConfirmed: false);
            using var client = await app.ClientForAsync("new@test.local");

            await (await client.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task Locking_an_account_ends_its_session_with_the_reason()
        {
            using var app = new TestApp();
            await app.CreateUserAsync("intern@test.local", UserRoles.Intern);
            using var intern = await app.ClientForAsync("intern@test.local");
            using var admin = await app.AdminClientAsync();
            var userId = await app.QueryDbAsync(db => Task.FromResult(db.Users.Single(u => u.Email == "intern@test.local").Id));

            await (await admin.PostJsonAsync($"/api/admin/users/{userId}/lock", new { reason = "Left the program" }))
                .ExpectAsync(HttpStatusCode.OK);

            var body = await (await intern.GetAsync("/api/account/profile")).ExpectAsync(HttpStatusCode.Forbidden);
            Assert.Equal(AccountLockService.LockedCode, body.GetProperty("code").GetString());
            Assert.True(body.GetProperty("signedOut").GetBoolean());
        }
    }
}
