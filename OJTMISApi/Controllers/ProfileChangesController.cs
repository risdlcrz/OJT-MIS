using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Data;
using OJTMISApi.Models;
using OJTMISApi.Services;

namespace OJTMISApi.Controllers
{
    /// <summary>
    /// HR review of the profile changes Supervisors and Interns ask for.
    /// Approving copies the new values onto the account, the intern record and
    /// the linked signatory; rejecting leaves everything as it was.
    /// </summary>
    [ApiController]
    [Route("api/admin/profile-changes")]
    [Authorize(Roles = UserRoles.HRAdmin)]
    [Produces("application/json")]
    public class ProfileChangesController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly AccountProfileService _profiles;

        public ProfileChangesController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            AccountProfileService profiles)
        {
            _context = context;
            _userManager = userManager;
            _profiles = profiles;
        }

        /// <summary>GET: api/admin/profile-changes?status=Pending&amp;search=...&amp;page=1&amp;pageSize=25</summary>
        [HttpGet]
        [ProducesResponseType(typeof(PagedResult<ProfileChangeRequestDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? status,
            [FromQuery] string? search,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            CancellationToken ct)
        {
            IQueryable<ProfileChangeRequest> query = _context.ProfileChangeRequests.AsNoTracking();

            var wanted = status?.Trim();
            if (!string.IsNullOrEmpty(wanted) && !wanted.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                var match = ProfileChangeStatus.All.FirstOrDefault(s => s.Equals(wanted, StringComparison.OrdinalIgnoreCase));
                if (match is null)
                {
                    return BadRequest(new { message = $"Status must be one of: {string.Join(", ", ProfileChangeStatus.All)}." });
                }
                query = query.Where(r => r.Status == match);
            }

            var term = Paging.SearchTerm(search);
            if (term is not null)
            {
                query = query.Where(r => r.UserName.ToLower().Contains(term) || r.UserEmail.ToLower().Contains(term));
            }

            var paged = await query
                .OrderByDescending(r => r.Status == ProfileChangeStatus.Pending)
                .ThenByDescending(r => r.RequestedAt)
                .ThenByDescending(r => r.Id)
                .ToPagedAsync(page, pageSize, ct);

            var items = paged.Items.Select(ProfileChangeRequestDto.From).ToList();
            return Ok(new PagedResult<ProfileChangeRequestDto>(items, paged.Total, paged.Page, paged.PageSize));
        }

        /// <summary>GET: api/admin/profile-changes/pending-count</summary>
        [HttpGet("pending-count")]
        public async Task<ActionResult<object>> PendingCount() =>
            Ok(new { count = await _context.ProfileChangeRequests.CountAsync(r => r.Status == ProfileChangeStatus.Pending) });

        /// <summary>POST: api/admin/profile-changes/{id}/approve</summary>
        [HttpPost("{id:int}/approve")]
        public async Task<ActionResult<ProfileChangeRequestDto>> Approve(int id)
        {
            var request = await _context.ProfileChangeRequests.FirstOrDefaultAsync(r => r.Id == id);
            if (request is null) return NotFound(new { message = $"Change request {id} was not found." });
            if (request.Status != ProfileChangeStatus.Pending)
            {
                return Conflict(new { message = $"This request was already {request.Status.ToLower()}." });
            }

            var reviewerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (request.UserId == reviewerId)
            {
                return BadRequest(new { message = "You cannot approve your own change request." });
            }

            var user = await _userManager.FindByIdAsync(request.UserId);
            if (user is null) return NotFound(new { message = "The account for this request no longer exists." });

            var records = await _profiles.LoadAsync(user);

            // Old values are re-read now: the record may have changed since the request.
            var requested = request.Changes.ToDictionary(c => c.Field, c => (string?)c.NewValue);
            var changes = AccountProfileService.Diff(records, requested, requested.Keys);

            if (await _profiles.ValidateAsync(records, changes) is { } problem)
            {
                return BadRequest(new { message = $"The request cannot be approved: {problem} Reject it and ask the user to submit a new one." });
            }

            _profiles.Apply(records, changes);

            request.Status = ProfileChangeStatus.Approved;
            request.ReviewedById = reviewerId;
            request.ReviewedByName = User.FindFirstValue(ClaimTypes.Name);
            request.ReviewedAt = AppClock.Now;

            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                $"/api/admin/profile-changes/{id}/approve",
                "Approved a profile change",
                changes.Count == 0
                    ? $"Approved change request #{id} of {request.UserName} ({request.UserEmail}). The values were already in place."
                    : $"Approved change request #{id} of {request.UserName} ({request.UserEmail}):\n{ProfileFields.Describe(changes)}");

            _profiles.Notify(
                user.Id,
                "Profile change approved",
                $"HR approved your changes to {string.Join(", ", request.Changes.Select(c => c.Label))}.",
                "/account.html");

            // Saves the request, log, notification, intern and signatory with the account.
            var result = await _userManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                return BadRequest(new { message = string.Join(" ", result.Errors.Select(e => e.Description)) });
            }

            return Ok(ProfileChangeRequestDto.From(request));
        }

        /// <summary>POST: api/admin/profile-changes/{id}/reject</summary>
        [HttpPost("{id:int}/reject")]
        public async Task<ActionResult<ProfileChangeRequestDto>> Reject(int id, [FromBody] RejectProfileChangeRequest body)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var request = await _context.ProfileChangeRequests.FirstOrDefaultAsync(r => r.Id == id);
            if (request is null) return NotFound(new { message = $"Change request {id} was not found." });
            if (request.Status != ProfileChangeStatus.Pending)
            {
                return Conflict(new { message = $"This request was already {request.Status.ToLower()}." });
            }

            var reason = body.Reason.Trim();
            request.Status = ProfileChangeStatus.Rejected;
            request.ReviewedById = User.FindFirstValue(ClaimTypes.NameIdentifier);
            request.ReviewedByName = User.FindFirstValue(ClaimTypes.Name);
            request.ReviewedAt = AppClock.Now;
            request.ReviewNote = reason;

            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                $"/api/admin/profile-changes/{id}/reject",
                "Rejected a profile change",
                $"Rejected change request #{id} of {request.UserName} ({request.UserEmail}). Reason: {reason}\n{ProfileFields.Describe(request.Changes)}");

            _profiles.Notify(
                request.UserId,
                "Profile change rejected",
                $"HR did not approve your changes to {string.Join(", ", request.Changes.Select(c => c.Label))}. Reason: {reason}",
                "/account.html");

            await _context.SaveChangesAsync();
            return Ok(ProfileChangeRequestDto.From(request));
        }
    }

    public class ProfileChangeRequestDto
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string UserEmail { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public List<ProfileFieldChange> Changes { get; set; } = new();
        public string Status { get; set; } = string.Empty;
        public DateTime RequestedAt { get; set; }
        public string? ReviewedByName { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? ReviewNote { get; set; }

        public static ProfileChangeRequestDto From(ProfileChangeRequest r) => new()
        {
            Id = r.Id,
            UserId = r.UserId,
            UserName = r.UserName,
            UserEmail = r.UserEmail,
            Role = r.Role,
            Changes = r.Changes,
            Status = r.Status,
            RequestedAt = r.RequestedAt,
            ReviewedByName = r.ReviewedByName,
            ReviewedAt = r.ReviewedAt,
            ReviewNote = r.ReviewNote
        };
    }

    public class RejectProfileChangeRequest
    {
        [Required(ErrorMessage = "Enter a reason for rejecting this request.")]
        [StringLength(500, MinimumLength = 3, ErrorMessage = "The reason must be 3 to 500 characters.")]
        public string Reason { get; set; } = string.Empty;
    }
}
