using Microsoft.EntityFrameworkCore;
using OJTMISApi.Models;

namespace OJTMISApi.Services
{
    /// <summary>
    /// One page of a list, as returned by list endpoints when the caller
    /// asks for a page (<c>?page=1&amp;pageSize=25</c>).
    /// </summary>
    public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
    {
        public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
    }

    public static class Paging
    {
        public const int DefaultPageSize = 25;
        public const int MaxPageSize = 100;

        /// <summary>Page is at least 1; page size is between 1 and <see cref="MaxPageSize"/>.</summary>
        public static (int Page, int PageSize) Normalize(int? page, int? pageSize)
        {
            var size = pageSize is null or < 1 ? DefaultPageSize : Math.Min(pageSize.Value, MaxPageSize);
            var number = page is null or < 1 ? 1 : page.Value;
            return (number, size);
        }

        /// <summary>
        /// Counts the query and loads one page of it. A page past the end is
        /// moved back to the last page, so deleting the only row on the last
        /// page shows the page before it instead of an empty table.
        /// The query must already be ordered.
        /// </summary>
        public static async Task<PagedResult<T>> ToPagedAsync<T>(
            this IQueryable<T> query, int? page, int? pageSize, CancellationToken ct = default)
        {
            var (number, size) = Normalize(page, pageSize);
            var total = await query.CountAsync(ct);

            var lastPage = Math.Max(1, (int)Math.Ceiling(total / (double)size));
            number = Math.Min(number, lastPage);

            var items = await query
                .Skip((number - 1) * size)
                .Take(size)
                .ToListAsync(ct);

            return new PagedResult<T>(items, total, number, size);
        }

        /// <summary>Lower-cased, trimmed search term, or null when there is nothing to search for.</summary>
        public static string? SearchTerm(string? search)
        {
            var term = search?.Trim();
            return string.IsNullOrEmpty(term) ? null : term.ToLowerInvariant();
        }
    }

    /// <summary>Filters and ordering for the list endpoints, kept here so they can be tested.</summary>
    public static class ListQueries
    {
        /// <summary>Applicants list tab: everyone not yet hired.</summary>
        public const string ApplicantViewList = "list";

        /// <summary>Schedule Orientation tab: accepted, not hired, orientation not yet confirmed.</summary>
        public const string ApplicantViewSchedule = "schedule";

        public static IQueryable<Applicant> Applicants(IQueryable<Applicant> query, string? view, string? search)
        {
            if (string.Equals(view, ApplicantViewList, StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(a => !a.Hired);
            }
            else if (string.Equals(view, ApplicantViewSchedule, StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(a => !a.Hired && a.Accepted && !a.OrientationConfirmed);
            }

            var term = Paging.SearchTerm(search);
            if (term is not null)
            {
                query = query.Where(a =>
                    a.ApplicantNo.ToLower().Contains(term) ||
                    a.FirstName.ToLower().Contains(term) ||
                    a.LastName.ToLower().Contains(term) ||
                    a.Email.ToLower().Contains(term) ||
                    a.Program.ToLower().Contains(term) ||
                    a.SchoolName.ToLower().Contains(term));
            }

            return query
                .OrderBy(a => a.LastName)
                .ThenBy(a => a.FirstName)
                .ThenBy(a => a.Id);
        }

        /// <summary>
        /// Intern List. With no status, shows Hired and Completed interns
        /// (completed ones stay so HR can generate the COC from the row).
        /// </summary>
        /// <param name="schools">When given, the search also matches the school's abbreviation (e.g. "PUP").</param>
        public static IQueryable<Intern> Interns(
            IQueryable<Intern> query, string? status, string? search, IQueryable<School>? schools = null)
        {
            query = string.IsNullOrWhiteSpace(status)
                ? query.Where(x => x.Status == "Hired" || x.Status == "Completed")
                : query.Where(x => x.Status == status);

            var term = Paging.SearchTerm(search);
            if (term is not null)
            {
                if (schools is null)
                {
                    query = query.Where(x =>
                        x.FullName.ToLower().Contains(term) ||
                        (x.Email ?? "").ToLower().Contains(term) ||
                        (x.School ?? "").ToLower().Contains(term) ||
                        (x.ApplicantNo ?? "").ToLower().Contains(term) ||
                        (x.ApplicantOffice ?? "").ToLower().Contains(term));
                }
                else
                {
                    var abbreviated = schools
                        .Where(s => (s.Abbreviation ?? "").ToLower().Contains(term))
                        .Select(s => s.Name);

                    query = query.Where(x =>
                        x.FullName.ToLower().Contains(term) ||
                        (x.Email ?? "").ToLower().Contains(term) ||
                        (x.School ?? "").ToLower().Contains(term) ||
                        (x.ApplicantNo ?? "").ToLower().Contains(term) ||
                        (x.ApplicantOffice ?? "").ToLower().Contains(term) ||
                        abbreviated.Contains(x.School));
                }
            }

            return query
                .OrderBy(x => x.FullName)
                .ThenBy(x => x.Id);
        }

        public static IQueryable<ApplicationUser> Users(IQueryable<ApplicationUser> query, string? search)
        {
            var term = Paging.SearchTerm(search);
            if (term is not null)
            {
                query = query.Where(u =>
                    (u.FirstName + " " + u.LastName).ToLower().Contains(term) ||
                    (u.Email ?? "").ToLower().Contains(term) ||
                    (u.Office ?? "").ToLower().Contains(term));
            }

            return query
                .OrderBy(u => u.FirstName)
                .ThenBy(u => u.LastName)
                .ThenBy(u => u.Id);
        }
    }
}
