using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Data;
using OJTMISApi.Models;
using OJTMISApi.Services;

namespace OJTMISApi.Controllers
{
    /// <summary>Request body to preview the start and end date.</summary>
    public class EstimateDatesRequest
    {
        public string? HireDate { get; set; }

        [Range(1, 3650, ErrorMessage = "Duration must be between 1 and 3650 days.")]
        public int DurationDays { get; set; } = 1;
        public bool ExcludeFriday { get; set; }
    }

    /// <summary>Request body to hire an applicant.</summary>
    public class HireApplicantRequest
    {
        [Range(1, int.MaxValue, ErrorMessage = "Please select an intern request.")]
        public int RequestId { get; set; }
        public string? HireDate { get; set; }
        public int DurationDays { get; set; }
        public bool ExcludeFriday { get; set; }
        public string? Remarks { get; set; }
        public string? Office { get; set; }
    }

    [Authorize(Roles = UserRoles.HRAdmin)]
    [ApiController]
    [Route("api/[controller]")]
    [Produces("application/json")]
    public class ApplicantsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ApplicantsController> _logger;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly AccountProvisioningService _accounts;

        public ApplicantsController(
            ApplicationDbContext context,
            ILogger<ApplicantsController> logger,
            UserManager<ApplicationUser> userManager,
            AccountProvisioningService accounts)
        {
            _context = context;
            _logger = logger;
            _userManager = userManager;
            _accounts = accounts;
        }

        /// <summary>
        /// GET: api/applicants?view=list&amp;search=...&amp;page=1&amp;pageSize=25
        /// view: "list" (not hired) or "schedule" (accepted, awaiting orientation); omit for all.
        /// With page, returns { items, total, page, pageSize, totalPages }; without it, a plain array.
        /// </summary>
        [HttpGet]
        [ProducesResponseType(typeof(PagedResult<Applicant>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? view,
            [FromQuery] string? search,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            CancellationToken ct)
        {
            var query = ListQueries.Applicants(_context.Applicants.AsNoTracking(), view, search);

            if (page is null)
            {
                return Ok(await query.ToListAsync(ct));
            }

            return Ok(await query.ToPagedAsync(page, pageSize, ct));
        }

        /// <summary>GET: api/applicants/{id}</summary>
        [HttpGet("{id:int}")]
        public async Task<ActionResult<Applicant>> GetById(int id)
        {
            var applicant = await _context.Applicants.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
            if (applicant is null) return NotFound(new { message = $"Applicant with id {id} was not found." });
            return Ok(applicant);
        }

        /// <summary>
        /// POST: api/applicants
        /// Creates an applicant number if there is none (2026-001).
        /// </summary>
        [HttpPost]
        public async Task<ActionResult<Applicant>> Create([FromBody] Applicant applicant)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            if (await _context.Applicants.AnyAsync(a => a.ApplicantNo == applicant.ApplicantNo))
            {
                return Conflict(new { message = "An applicant with the same applicant number already exists." });
            }

            var entity = new Applicant();
            Map(applicant, entity);
            entity.ApplicantNo = string.IsNullOrWhiteSpace(applicant.ApplicantNo)
                ? await NextApplicantNoAsync()
                : applicant.ApplicantNo.Trim();
            entity.Id = 0;
            entity.Hired = false;
            entity.CreatedAt = AppClock.Now;
            entity.UpdatedAt = AppClock.Now;

            _context.Applicants.Add(entity);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetById), new { id = entity.Id }, entity);
        }

        /// <summary>PUT: api/applicants/{id}</summary>
        [HttpPut("{id:int}")]
        public async Task<ActionResult<Applicant>> Update(int id, [FromBody] Applicant applicant)
        {
            if (id != applicant.Id) return BadRequest(new { message = "The id in the URL does not match the id in the body." });
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var existing = await _context.Applicants.FirstOrDefaultAsync(a => a.Id == id);
            if (existing is null) return NotFound(new { message = $"Applicant with id {id} was not found." });

            if (!string.IsNullOrWhiteSpace(applicant.ApplicantNo)
                && applicant.ApplicantNo.Trim() != existing.ApplicantNo
                && await _context.Applicants.AnyAsync(a => a.ApplicantNo == applicant.ApplicantNo.Trim()))
            {
                return Conflict(new { message = "An applicant with the same applicant number already exists." });
            }

            // Accepting an applicant needs a school whose MOA has not expired.
            if (!existing.Accepted && applicant.Accepted)
            {
                var school = await FindSchoolAsync(applicant.SchoolName);
                if (MoaExpiration.IsExpired(school))
                {
                    return BadRequest(new { message = MoaExpiration.BlockedMessage(school!), code = "MOA_EXPIRED" });
                }
            }

            var beforeAccepted = existing.Accepted;
            var beforeRejected = existing.Rejected;
            var beforeConfirmed = existing.OrientationConfirmed;
            var beforeRequest = existing.RequestNo;
            var beforeAddress = existing.HouseAddress ?? string.Empty;
            var applicantName = $"{existing.LastName}, {existing.FirstName}".Trim().Trim(',');

            Map(applicant, existing);
            if (!string.IsNullOrWhiteSpace(applicant.ApplicantNo))
            {
                existing.ApplicantNo = applicant.ApplicantNo.Trim();
            }
            existing.UpdatedAt = AppClock.Now;

            var (action, details) = DescribeApplicantChange(
                applicantName,
                beforeAccepted,
                beforeRejected,
                beforeConfirmed,
                beforeRequest,
                beforeAddress,
                existing);

            ActivityLogWriter.Add(
                _context,
                User,
                "PUT",
                $"/api/applicants/{id}",
                action,
                details);

            await _context.SaveChangesAsync();
            return Ok(existing);
        }

        /// <summary>DELETE: api/applicants/{id}</summary>
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            var applicant = await _context.Applicants.FindAsync(id);
            if (applicant is null) return NotFound(new { message = $"Applicant with id {id} was not found." });

            if (applicant.Hired)
            {
                return Conflict(new { message = "Cannot delete an applicant who has already been hired. Remove the intern record first." });
            }

            _context.Applicants.Remove(applicant);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        /// <summary>
        /// POST: api/applicants/estimate-dates
        /// Previews the estimated start and end date before saving.
        /// This is where the ExcludeFriday flag is used.
        /// </summary>
        [HttpPost("estimate-dates")]
        public ActionResult<object> EstimateDates([FromBody] EstimateDatesRequest request)
        {
            if (!DateTime.TryParse(request.HireDate, out var hireDate))
            {
                return BadRequest(new { message = "Please provide a valid hire date." });
            }

            var (start, end) = OjtDateCalculator.Compute(hireDate.Date, request.DurationDays, request.ExcludeFriday);

            return Ok(new
            {
                hireDate = hireDate.Date.ToString("yyyy-MM-dd"),
                durationDays = request.DurationDays,
                excludeFriday = request.ExcludeFriday,
                startDate = start.ToString("yyyy-MM-dd"),
                endDate = end.ToString("yyyy-MM-dd"),
                totalCalendarDays = (int)(end - start).TotalDays + 1
            });
        }

        /// <summary>
        /// POST: api/applicants/{id}/hire
        /// Copies the applicant's full profile to a new Intern, works out the
        /// start and end date, uses up one slot of the request, and marks
        /// the applicant as Hired.
        /// </summary>
        [HttpPost("{id:int}/hire")]
        public async Task<ActionResult<object>> Hire(int id, [FromBody] HireApplicantRequest request)
        {
            var applicant = await _context.Applicants.FirstOrDefaultAsync(a => a.Id == id);
            if (applicant is null) return NotFound(new { message = $"Applicant with id {id} was not found." });

            if (applicant.Hired)
            {
                return Conflict(new { message = "This applicant has already been hired." });
            }

            if (!DateTime.TryParse(request.HireDate, out var hireDate))
            {
                return BadRequest(new { message = "Please provide a valid hire date." });
            }

            var duration = request.DurationDays < 1 ? 1 : request.DurationDays;

            var internRequest = await _context.InternRequests.FirstOrDefaultAsync(r => r.Id == request.RequestId);
            if (internRequest is null)
            {
                return BadRequest(new { message = "The selected intern request does not exist." });
            }

            if (!internRequest.HasSlots)
            {
                return Conflict(new { message = $"Request from {internRequest.OfficeName} has no available slots left." });
            }

            var (start, end) = OjtDateCalculator.Compute(hireDate.Date, duration, request.ExcludeFriday);

            var fullName = BuildFullName(applicant);
            var now = AppClock.Now;

            // Look up the school from the Schools table to ensure exact name match for abbreviation lookup
            var school = await FindSchoolAsync(applicant.SchoolName);

            if (school is null)
            {
                return BadRequest(new { message = $"The school '{applicant.SchoolName}' does not exist in the schools list. Please add it first." });
            }

            if (MoaExpiration.IsExpired(school))
            {
                return BadRequest(new { message = MoaExpiration.BlockedMessage(school), code = "MOA_EXPIRED" });
            }

            var intern = new Intern
            {
                // Copy the applicant's full profile
                ApplicantId = applicant.Id,
                ApplicantNo = applicant.ApplicantNo,
                FirstName = applicant.FirstName,
                MiddleName = applicant.MiddleName,
                LastName = applicant.LastName,
                Suffix = applicant.Suffix,
                FullName = fullName,
                Email = applicant.Email,
                ContactNumber = applicant.ContactNumber,
                HouseAddress = applicant.HouseAddress,
                School = school.Name,
                SchoolName = school.Name,
                EducationLevel = applicant.EducationLevel,
                Program = applicant.Program,
                CoordName = applicant.CoordName,
                RequiredHours = applicant.RequiredHours,
                GuardianName = applicant.GuardianName,
                GuardianContact = applicant.GuardianContact,
                RequirementsCsv = applicant.RequirementsCsv,
                ApplicantOffice = string.IsNullOrWhiteSpace(internRequest.OfficeName)
                    ? applicant.ApplicantOffice
                    : internRequest.OfficeName.Trim(),
                Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? applicant.Remarks : request.Remarks!.Trim(),

                RequestId = internRequest.Id,
                Status = "Hired",

                // OJT schedule
                HireDate = hireDate.Date,
                DurationDays = duration,
                ExcludeFriday = request.ExcludeFriday,
                StartDate = start,
                EndDate = end,

                CreatedAt = now,
                UpdatedAt = now
            };

            // Mark the applicant as Hired and save all the details
            applicant.Hired = true;
            applicant.Accepted = true;
            applicant.Rejected = false;
            applicant.RequestNo = internRequest.Id;
            applicant.RequestNoLabel = $"#{internRequest.Id} - {internRequest.OfficeName}";
            applicant.ApplicantOffice = intern.ApplicantOffice;
            applicant.Remarks = intern.Remarks;
            applicant.HireDate = hireDate.Date;
            applicant.DurationDays = duration;
            applicant.ExcludeFriday = request.ExcludeFriday;
            applicant.StartDate = start;
            applicant.EndDate = end;
            applicant.ActionDate = hireDate.Date;
            applicant.UpdatedAt = now;

            // Use up one slot
            internRequest.Filled += 1;
            internRequest.UpdatedAt = now;

            _context.Interns.Add(intern);
            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                $"/api/applicants/{id}/hire",
                "Approved and hired an applicant",
                $"Hired {fullName} and opened an intern record.");
            await _context.SaveChangesAsync();

            // Give the new intern a user account, using the email from the
            // application and a random temporary password.
            var account = await EnsureInternAccountAsync(applicant);

            return Ok(new
            {
                message = $"Intern profile created for {fullName}.",
                intern,
                startDate = start.ToString("yyyy-MM-dd"),
                endDate = end.ToString("yyyy-MM-dd"),
                account
            });
        }

        /* ---------------- Helpers ---------------- */

        /// <summary>The school with this name (ignoring case and spaces at the ends), or null.</summary>
        private Task<School?> FindSchoolAsync(string? name)
        {
            var key = (name ?? string.Empty).ToLower().Trim();
            return _context.Schools
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Name != null && s.Name.ToLower().Trim() == key);
        }

        private sealed record InternAccountResult(
            bool Created,
            string? Email,
            bool Emailed,
            string? Warning);

        /// <summary>
        /// Creates an Intern user account when the applicant is hired.
        /// If the email already has an account, it only makes sure that
        /// account has the Intern role.
        /// </summary>
        private async Task<InternAccountResult> EnsureInternAccountAsync(Applicant applicant)
        {
            var email = applicant.Email?.Trim();
            if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            {
                return new(false, null, false,
                    "The applicant has no valid email, so no user account was created.");
            }

            // Hiring is HR's approval; the intern verifies the applicant email
            // from the activation link.
            var result = await _accounts.CreateAsync(
                email, applicant.FirstName, applicant.LastName, applicant.ApplicantOffice, UserRoles.Intern);

            switch (result.Status)
            {
                case ProvisionStatus.AlreadyExists:
                    var existing = result.User!;
                    if (!await _userManager.IsInRoleAsync(existing, UserRoles.Intern))
                    {
                        await _userManager.AddToRoleAsync(existing, UserRoles.Intern);
                    }

                    if (!existing.IsApproved)
                    {
                        existing.IsApproved = true;
                        await _userManager.UpdateAsync(existing);
                    }

                    return new(false, email, false,
                        "An account with this email already exists; Intern access was ensured.");

                case ProvisionStatus.Created:
                    return new(true, email, true, null);

                case ProvisionStatus.CreatedEmailFailed:
                    return new(true, email, false,
                        "The account was created, but the activation email could not be sent. The intern can use Forgot Password, which also verifies the email.");

                default:
                    return new(false, email, false,
                        "The intern was hired, but the user account could not be created.");
            }
        }

        private static string BuildFullName(Applicant a)
        {
            var name = string.IsNullOrWhiteSpace(a.MiddleName)
                ? $"{a.LastName}, {a.FirstName}"
                : $"{a.LastName}, {a.FirstName} {a.MiddleName}";

            return string.IsNullOrWhiteSpace(a.Suffix) ? name : $"{name} {a.Suffix}";
        }

        private async Task<string> NextApplicantNoAsync()
        {
            var year = AppClock.Now.Year;
            var prefix = $"{year}-";

            // Use the highest number (not the count), so a number is never
            // reused, even after applicants were deleted.
            var nos = await _context.Applicants
                .Where(a => a.ApplicantNo.StartsWith(prefix))
                .Select(a => a.ApplicantNo)
                .ToListAsync();

            var max = 0;
            foreach (var no in nos)
            {
                var tail = no.Substring(prefix.Length);
                if (int.TryParse(tail, out var n) && n > max) max = n;
            }

            var next = $"{prefix}{max + 1:D3}";

            // Make sure the number is not taken yet (in case of gaps in the numbering).
            while (await _context.Applicants.AnyAsync(a => a.ApplicantNo == next))
            {
                max++;
                next = $"{prefix}{max + 1:D3}";
            }

            return next;
        }

        private static (string Action, string Details) DescribeApplicantChange(
            string name,
            bool beforeAccepted,
            bool beforeRejected,
            bool beforeConfirmed,
            int? beforeRequest,
            string beforeAddress,
            Applicant current)
        {
            if (!beforeRejected && current.Rejected)
            {
                return ("Rejected an applicant", $"Rejected {name}.");
            }

            if (!beforeAccepted && current.Accepted)
            {
                return ("Accepted an applicant", $"Accepted {name} and moved them to orientation scheduling.");
            }

            if (!beforeConfirmed && current.OrientationConfirmed)
            {
                var office = string.IsNullOrWhiteSpace(current.ApplicantOffice) ? current.OrientationOffice : current.ApplicantOffice;
                var where = string.IsNullOrWhiteSpace(office) ? "" : $" at {office}";
                return ("Confirmed an orientation", $"Confirmed orientation for {name}{where}.");
            }

            if (beforeRequest != current.RequestNo && current.RequestNo is int requestId)
            {
                var office = string.IsNullOrWhiteSpace(current.ApplicantOffice) ? current.OrientationOffice : current.ApplicantOffice;
                var where = string.IsNullOrWhiteSpace(office) ? "" : $" ({office})";
                return ("Assigned an applicant to a request", $"Assigned {name} to request #{requestId}{where}.");
            }

            if (!string.Equals(beforeAddress, current.HouseAddress ?? string.Empty, StringComparison.Ordinal))
            {
                return ("Updated an applicant profile", $"Updated the profile for {name}.");
            }

            return ("Updated an applicant", $"Updated {name}.");
        }

        /// <summary>Copies the fields from the DTO to the entity.</summary>
        private static void Map(Applicant src, Applicant dst)
        {
            dst.FirstName = src.FirstName?.Trim() ?? string.Empty;
            dst.MiddleName = src.MiddleName?.Trim() ?? string.Empty;
            dst.LastName = src.LastName?.Trim() ?? string.Empty;
            dst.Suffix = src.Suffix?.Trim() ?? string.Empty;
            dst.Email = src.Email?.Trim() ?? string.Empty;
            dst.ContactNumber = src.ContactNumber?.Trim() ?? string.Empty;
            dst.HouseAddress = src.HouseAddress?.Trim() ?? string.Empty;
            dst.SchoolName = src.SchoolName?.Trim() ?? string.Empty;
            dst.EducationLevel = src.EducationLevel?.Trim() ?? string.Empty;
            dst.Program = src.Program?.Trim() ?? string.Empty;
            dst.CoordName = src.CoordName?.Trim() ?? string.Empty;
            dst.RequiredHours = src.RequiredHours;
            dst.GuardianName = src.GuardianName?.Trim() ?? string.Empty;
            dst.GuardianContact = src.GuardianContact?.Trim() ?? string.Empty;

            // Requirements: take them from the CSV (from the DTO) or from the array.
            var csv = src.RequirementsCsv;
            if (string.IsNullOrWhiteSpace(csv)) csv = null;
            if (csv is not null) dst.RequirementsCsv = csv;
            else dst.Requirements = src.Requirements ?? Array.Empty<bool>();

            dst.Accepted = src.Accepted;
            dst.Rejected = src.Rejected;
            dst.ApplicantOffice = src.ApplicantOffice?.Trim() ?? string.Empty;
            dst.Remarks = src.Remarks?.Trim() ?? string.Empty;
            dst.RequestNo = src.RequestNo;
            dst.RequestNoLabel = src.RequestNoLabel?.Trim() ?? string.Empty;
            dst.ActionDate = src.ActionDate;

            // Orientation: take it from the flat fields or from the "orientation" object.
            if (src.OrientationDate.HasValue) dst.OrientationDate = src.OrientationDate;
            if (!string.IsNullOrWhiteSpace(src.OrientationTime)) dst.OrientationTime = src.OrientationTime.Trim();
            if (!string.IsNullOrWhiteSpace(src.OrientationOffice)) dst.OrientationOffice = src.OrientationOffice.Trim();
            dst.OrientationConfirmed = src.OrientationConfirmed;
        }
    }
}
