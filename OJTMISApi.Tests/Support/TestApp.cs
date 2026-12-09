using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OJTMISApi.Data;
using OJTMISApi.Models;
using OJTMISApi.Services;

namespace OJTMISApi.Tests.Support
{
    /// <summary>
    /// The real API (Program.cs: routing, auth, filters, middleware) running
    /// in memory, with three swaps: an in-memory database, a mailbox that keeps
    /// every email instead of sending it, and a temporary folder for pictures.
    /// Create one per test so each test starts empty.
    /// </summary>
    public sealed class TestApp : WebApplicationFactory<Program>
    {
        public const string AdminEmail = "hradmin@test.local";
        public const string AdminPassword = "Admin#Pass123";

        private readonly string _databaseName = "ojt-" + Guid.NewGuid().ToString("N");
        private readonly string _avatarPath = Path.Combine(Path.GetTempPath(), "ojt-test-avatars-" + Guid.NewGuid().ToString("N"));

        public FakeMailbox Mailbox { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // Not "Development": that would load the developer's user secrets
            // (real connection string, Mailtrap token) into the test.
            builder.UseEnvironment("Testing");

            builder.UseSetting("ConnectionStrings:DefaultConnection", "Server=unused-in-tests");
            builder.UseSetting("Jwt:SigningKey", "integration-tests-signing-key-0123456789abcdefghijklmnop");
            builder.UseSetting("Seed:AdminEmail", AdminEmail);
            builder.UseSetting("Seed:AdminPassword", AdminPassword);
            builder.UseSetting("Uploads:AvatarPath", _avatarPath);

            builder.ConfigureTestServices(services =>
            {
                // Replace SQL Server with a private in-memory database.
                services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
                services.AddDbContext<ApplicationDbContext>((sp, options) => options
                    .UseInMemoryDatabase(_databaseName)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                    .AddInterceptors(sp.GetRequiredService<NotificationInterceptor>()));

                services.RemoveAll<IEmailService>();
                services.AddSingleton<IEmailService>(Mailbox);
            });
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && Directory.Exists(_avatarPath)) Directory.Delete(_avatarPath, recursive: true);
        }

        /// <summary>Runs code against the app's database (and other services) in a fresh scope.</summary>
        public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> work)
        {
            using var scope = Services.CreateScope();
            return await work(scope.ServiceProvider);
        }

        public Task WithDbAsync(Func<ApplicationDbContext, Task> work) =>
            WithScopeAsync<object?>(async sp =>
            {
                var db = sp.GetRequiredService<ApplicationDbContext>();
                await work(db);
                await db.SaveChangesAsync();
                return null;
            });

        public Task<T> QueryDbAsync<T>(Func<ApplicationDbContext, Task<T>> query) =>
            WithScopeAsync(sp => query(sp.GetRequiredService<ApplicationDbContext>()));

        /// <summary>
        /// Creates a ready-to-use account (verified and approved unless told
        /// otherwise) with the given role.
        /// </summary>
        public Task<ApplicationUser> CreateUserAsync(
            string email,
            string role,
            string? office = null,
            bool emailConfirmed = true,
            bool approved = true) =>
            WithScopeAsync(async sp =>
            {
                var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
                var user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    FirstName = email.Split('@')[0],
                    LastName = "Test",
                    Office = office,
                    EmailConfirmed = emailConfirmed,
                    IsApproved = approved
                };

                var created = await users.CreateAsync(user, "Passw0rd!x");
                if (!created.Succeeded) throw new InvalidOperationException(string.Join(" ", created.Errors.Select(e => e.Description)));
                await users.AddToRoleAsync(user, role);
                return user;
            });

        /// <summary>
        /// A client signed in as the user, with a token minted the same way
        /// login does. Skips the login endpoint (and its per-IP rate limit),
        /// but every request still goes through the full token checks.
        /// </summary>
        public Task<HttpClient> ClientForAsync(string email) =>
            WithScopeAsync(async sp =>
            {
                var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
                var tokens = sp.GetRequiredService<JwtTokenService>();
                var user = await users.FindByEmailAsync(email)
                    ?? throw new InvalidOperationException($"No user {email}.");
                var (token, _) = await tokens.CreateAsync(user);
                return Bearer(token);
            });

        public Task<HttpClient> AdminClientAsync() => ClientForAsync(AdminEmail);

        public HttpClient Bearer(string token)
        {
            var client = CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    /// <summary>Keeps account emails so a test can read the temporary password and verification token.</summary>
    public sealed class FakeMailbox : IEmailService
    {
        public sealed record Activation(string Email, string TemporaryPassword, string ConfirmationToken);

        public ConcurrentQueue<Activation> Activations { get; } = new();
        public ConcurrentQueue<EmailRequest> Other { get; } = new();

        public Activation ActivationFor(string email) =>
            Activations.LastOrDefault(a => string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No activation email was sent to {email}.");

        public Task<string> SendAsync(EmailRequest message, CancellationToken cancellationToken = default)
        {
            Other.Enqueue(message);
            return Task.FromResult("test-" + Guid.NewGuid().ToString("N"));
        }

        public Task SendEmailAsync(string to, string subject, string htmlBody, byte[]? attachment = null,
            string? attachmentName = null, CancellationToken cancellationToken = default)
        {
            Other.Enqueue(new EmailRequest { To = { to }, Subject = subject, HtmlBody = htmlBody });
            return Task.CompletedTask;
        }

        public Task SendTemporaryPasswordAsync(string email, string name, string temporaryPassword,
            string confirmationToken, CancellationToken cancellationToken = default)
        {
            Activations.Enqueue(new Activation(email, temporaryPassword, confirmationToken));
            return Task.CompletedTask;
        }

        public Task SendEmailConfirmationAsync(string email, string name, string confirmationToken,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SendPasswordResetLinkAsync(string email, string name, string token,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    public static class HttpJson
    {
        /// <summary>Reads the reply as JSON, failing with the body when the status is not the expected one.</summary>
        public static async Task<System.Text.Json.JsonElement> ExpectAsync(this HttpResponseMessage response, System.Net.HttpStatusCode status)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == status,
                $"Expected {(int)status} {status} from {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri?.PathAndQuery} " +
                $"but got {(int)response.StatusCode} {response.StatusCode}: {body}");
            return string.IsNullOrWhiteSpace(body)
                ? default
                : System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
        }

        public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
            client.PostAsJsonAsync(url, body);
    }
}
