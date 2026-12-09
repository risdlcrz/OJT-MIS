using OJTMISApi.Models;
using OJTMISApi.Services;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests
{
    public class PagingTests
    {
        [Theory]
        [InlineData(null, null, 1, Paging.DefaultPageSize)]
        [InlineData(0, 0, 1, Paging.DefaultPageSize)]
        [InlineData(-3, -1, 1, Paging.DefaultPageSize)]
        [InlineData(4, 10, 4, 10)]
        [InlineData(2, 5000, 2, Paging.MaxPageSize)]
        public void Normalize_clamps_page_and_size(int? page, int? size, int expectedPage, int expectedSize)
        {
            Assert.Equal((expectedPage, expectedSize), Paging.Normalize(page, size));
        }

        [Fact]
        public async Task Returns_the_requested_page_and_the_total()
        {
            using var db = TestDb.Create();
            for (var i = 1; i <= 23; i++) db.Applicants.Add(Applicant(i, $"Last{i:00}"));
            await db.SaveChangesAsync();

            var result = await ListQueries.Applicants(db.Applicants, null, null).ToPagedAsync(3, 10);

            Assert.Equal(23, result.Total);
            Assert.Equal(3, result.TotalPages);
            Assert.Equal(3, result.Page);
            Assert.Equal(new[] { "Last21", "Last22", "Last23" }, result.Items.Select(a => a.LastName));
        }

        [Fact]
        public async Task A_page_past_the_end_moves_back_to_the_last_page()
        {
            using var db = TestDb.Create();
            for (var i = 1; i <= 12; i++) db.Applicants.Add(Applicant(i, $"Last{i:00}"));
            await db.SaveChangesAsync();

            var result = await ListQueries.Applicants(db.Applicants, null, null).ToPagedAsync(9, 5);

            Assert.Equal(3, result.Page);
            Assert.Equal(2, result.Items.Count);
        }

        [Fact]
        public async Task An_empty_list_is_page_one_with_no_items()
        {
            using var db = TestDb.Create();

            var result = await ListQueries.Applicants(db.Applicants, null, null).ToPagedAsync(2, 10);

            Assert.Equal(1, result.Page);
            Assert.Equal(0, result.Total);
            Assert.Empty(result.Items);
        }

        [Fact]
        public async Task Applicant_views_filter_hired_and_schedulable()
        {
            using var db = TestDb.Create();
            db.Applicants.AddRange(
                Applicant(1, "Hired", a => a.Hired = true),
                Applicant(2, "New"),
                Applicant(3, "Accepted", a => a.Accepted = true),
                Applicant(4, "Confirmed", a => { a.Accepted = true; a.OrientationConfirmed = true; }));
            await db.SaveChangesAsync();

            var list = ListQueries.Applicants(db.Applicants, "list", null).Select(a => a.LastName).ToList();
            var schedule = ListQueries.Applicants(db.Applicants, "schedule", null).Select(a => a.LastName).ToList();
            var all = ListQueries.Applicants(db.Applicants, null, null).Count();

            Assert.Equal(new[] { "Accepted", "Confirmed", "New" }, list);
            Assert.Equal(new[] { "Accepted" }, schedule);
            Assert.Equal(4, all);
        }

        [Fact]
        public async Task Applicant_search_ignores_case_and_matches_several_fields()
        {
            using var db = TestDb.Create();
            db.Applicants.AddRange(
                Applicant(1, "Santos", a => a.Program = "BS Information Technology"),
                Applicant(2, "Reyes", a => a.Email = "reyes@school.edu"),
                Applicant(3, "Cruz"));
            await db.SaveChangesAsync();

            Assert.Equal(new[] { "Santos" }, Names(db, "information"));
            Assert.Equal(new[] { "Reyes" }, Names(db, "  REYES@ "));
            Assert.Equal(new[] { "Cruz" }, Names(db, "app-0003"));
            Assert.Equal(3, Names(db, "   ").Length);
        }

        [Fact]
        public async Task Intern_list_defaults_to_hired_and_completed_and_searches_office()
        {
            using var db = TestDb.Create();
            db.Interns.AddRange(
                new Intern { FullName = "Ana Hired", Status = "Hired", ApplicantOffice = "ISDMD" },
                new Intern { FullName = "Ben Done", Status = "Completed", ApplicantOffice = "HRMO" },
                new Intern { FullName = "Cy Applicant", Status = "Applicant", ApplicantOffice = "ISDMD" });
            await db.SaveChangesAsync();

            var defaults = ListQueries.Interns(db.Interns, null, null).Select(i => i.FullName).ToList();
            var isdmd = ListQueries.Interns(db.Interns, null, "isdmd").Select(i => i.FullName).ToList();
            var applicants = ListQueries.Interns(db.Interns, "Applicant", null).Select(i => i.FullName).ToList();

            Assert.Equal(new[] { "Ana Hired", "Ben Done" }, defaults);
            Assert.Equal(new[] { "Ana Hired" }, isdmd);
            Assert.Equal(new[] { "Cy Applicant" }, applicants);
        }

        [Fact]
        public async Task Intern_search_matches_the_school_abbreviation()
        {
            using var db = TestDb.Create();
            db.Schools.Add(new School { Name = "Polytechnic University of the Philippines", Abbreviation = "PUP" });
            db.Interns.AddRange(
                new Intern { FullName = "Ana", Status = "Hired", School = "Polytechnic University of the Philippines" },
                new Intern { FullName = "Ben", Status = "Hired", School = "Other College" });
            await db.SaveChangesAsync();

            var found = ListQueries.Interns(db.Interns, null, "pup", db.Schools).Select(i => i.FullName).ToList();

            Assert.Equal(new[] { "Ana" }, found);
        }

        [Fact]
        public async Task User_search_matches_full_name_email_and_office()
        {
            using var db = TestDb.Create();
            db.Users.AddRange(
                new ApplicationUser { Id = "1", FirstName = "Maria", LastName = "Clara", Email = "mc@x.ph", Office = "Accounting" },
                new ApplicationUser { Id = "2", FirstName = "Jose", LastName = "Rizal", Email = "jr@x.ph", Office = null });
            await db.SaveChangesAsync();

            Assert.Equal(new[] { "1" }, ListQueries.Users(db.Users, "maria clara").Select(u => u.Id));
            Assert.Equal(new[] { "2" }, ListQueries.Users(db.Users, "JR@").Select(u => u.Id));
            Assert.Equal(new[] { "1" }, ListQueries.Users(db.Users, "account").Select(u => u.Id));
        }

        private static string[] Names(Data.ApplicationDbContext db, string search) =>
            ListQueries.Applicants(db.Applicants, null, search).Select(a => a.LastName).ToArray();

        private static Applicant Applicant(int n, string lastName, Action<Applicant>? change = null)
        {
            var applicant = new Applicant
            {
                ApplicantNo = $"APP-{n:0000}",
                FirstName = "First",
                LastName = lastName,
                Email = $"a{n}@example.com"
            };
            change?.Invoke(applicant);
            return applicant;
        }
    }
}
