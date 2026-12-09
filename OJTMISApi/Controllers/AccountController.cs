using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OJTMISApi.Data;
using OJTMISApi.Models;
using OJTMISApi.Services;

namespace OJTMISApi.Controllers
{
    [ApiController]
    [Route("api/account")]
    [Authorize]
    [Produces("application/json")]
    public class AccountController : ControllerBase
    {
        /// <summary>Where HR reviews profile change requests.</summary>
        public const string ReviewLink = "/account.html#changes";

        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly UploadOptions _uploads;
        private readonly AvatarStore _avatars;
        private readonly AccountProfileService _profiles;
        private readonly InternCompletionService _completion;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            ApplicationDbContext context,
            IOptions<UploadOptions> uploads,
            AvatarStore avatars,
            AccountProfileService profiles,
            InternCompletionService completion)
        {
            _userManager = userManager;
            _context = context;
            _uploads = uploads.Value;
            _avatars = avatars;
            _profiles = profiles;
            _completion = completion;
        }

        /// <summary>GET: api/account/profile</summary>
        [HttpGet("profile")]
        public async Task<ActionResult<AccountProfile>> GetProfile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized(new { message = "Session is no longer valid." });

            return Ok(await BuildProfileAsync(user));
        }

        /// <summary>
        /// PUT: api/account/profile
        /// Contact details and the profile picture change right away. For a
        /// Supervisor or Intern, changes to important details (see
        /// <see cref="ProfileFields.NeedsApproval"/>) become a request that an
        /// HR Admin approves; an HR Admin's own changes apply right away.
        /// Every change is written to the activity log with old and new values.
        /// </summary>
        [HttpPut("profile")]
        [UploadRequestLimit(nameof(UploadOptions.Avatar))]
        public async Task<ActionResult<AccountProfile>> UpdateProfile([FromBody] UpdateProfileRequest request)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized(new { message = "Session is no longer valid." });

            var records = await _profiles.LoadAsync(user);
            var changes = AccountProfileService.Diff(records, request.ToValues(), records.EditableFields);

            // AvatarUrl is one of: empty (remove the picture), the URL already
            // saved (no change), or a new picture as a data URL, which the client
            // resizes to a JPEG. A new picture is checked for type, size and the
            // image's own bytes, then saved as a file; any other value is refused.
            var submittedAvatar = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
            var avatarChanged = !string.Equals(submittedAvatar, user.AvatarUrl, StringComparison.Ordinal);
            var isNewAvatar = avatarChanged && submittedAvatar is not null;

            if (isNewAvatar &&
                UploadValidator.ValidateDataUrl(submittedAvatar!, _uploads.Avatar) is { } avatarError)
            {
                return BadRequest(new { message = avatarError });
            }

            if (await _profiles.ValidateAsync(records, changes) is { } problem)
            {
                return BadRequest(new { message = problem });
            }

            var forApproval = records.IsHrAdmin
                ? new List<ProfileFieldChange>()
                : changes.Where(c => ProfileFields.NeedsApproval.Contains(c.Field)).ToList();
            var direct = changes.Except(forApproval).ToList();

            if (direct.Count == 0 && forApproval.Count == 0 && !avatarChanged)
            {
                var unchanged = await BuildProfileAsync(user);
                unchanged.Message = "There were no changes to save.";
                return Ok(unchanged);
            }

            if (direct.Count > 0 || avatarChanged)
            {
                var oldAvatarUrl = user.AvatarUrl;
                var newAvatarUrl = isNewAvatar
                    ? await _avatars.SaveDataUrlAsync(submittedAvatar!, HttpContext.RequestAborted)
                    : submittedAvatar;

                _profiles.Apply(records, direct);
                user.AvatarUrl = newAvatarUrl;

                // Saves the intern and signatory records along with the account.
                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    // Nothing points at the new file, so do not keep it.
                    if (isNewAvatar) _avatars.Delete(newAvatarUrl);

                    return BadRequest(new
                    {
                        message = string.Join(" ", result.Errors.Select(e => e.Description))
                    });
                }

                if (avatarChanged) _avatars.Delete(oldAvatarUrl);

                var lines = new List<string>();
                if (direct.Count > 0) lines.Add(ProfileFields.Describe(direct));
                if (avatarChanged) lines.Add(newAvatarUrl is null ? "Profile picture: removed" : "Profile picture: changed");

                ActivityLogWriter.Add(
                    _context,
                    User,
                    "PUT",
                    "/api/account/profile",
                    "Updated account profile",
                    $"{user.FullName} ({user.Email}) updated their profile.\n{string.Join("\n", lines)}");

                _profiles.Notify(
                    user.Id,
                    "Account updated",
                    avatarChanged && direct.Count == 0
                        ? "Your account profile picture was successfully updated."
                        : "Your account profile was successfully updated.");
            }

            ProfileChangeRequest? submittedRequest = null;
            if (forApproval.Count > 0)
            {
                submittedRequest = await SubmitChangeRequestAsync(records, forApproval);
            }

            await _context.SaveChangesAsync();

            var profile = await BuildProfileAsync(user);
            profile.Message = submittedRequest is null
                ? "Profile updated successfully."
                : direct.Count > 0 || avatarChanged
                    ? $"Some changes were saved. Changes to {Fields(submittedRequest)} were sent to HR for approval."
                    : $"Changes to {Fields(submittedRequest)} were sent to HR for approval.";
            return Ok(profile);
        }

        /// <summary>
        /// POST: api/account/profile/change-request/cancel
        /// Withdraws the signed-in user's pending change request.
        /// </summary>
        [HttpPost("profile/change-request/cancel")]
        public async Task<ActionResult<AccountProfile>> CancelChangeRequest()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized(new { message = "Session is no longer valid." });

            var pending = await _profiles.PendingRequestAsync(user.Id);
            if (pending is null)
            {
                return NotFound(new { message = "You have no pending change request." });
            }

            pending.Status = ProfileChangeStatus.Cancelled;
            pending.ReviewedAt = AppClock.Now;
            pending.ReviewNote = "Withdrawn by the user.";

            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                "/api/account/profile/change-request/cancel",
                "Withdrew a profile change request",
                $"{user.FullName} ({user.Email}) withdrew change request #{pending.Id}.\n{ProfileFields.Describe(pending.Changes)}");

            await _context.SaveChangesAsync();

            var profile = await BuildProfileAsync(user);
            profile.Message = "Your change request was withdrawn.";
            return Ok(profile);
        }

        /// <summary>
        /// Records the important changes for HR to review. A user has at most
        /// one pending request: a new one takes over the fields of the old one
        /// it replaces, so nothing asked for earlier is lost.
        /// </summary>
        private async Task<ProfileChangeRequest> SubmitChangeRequestAsync(
            ProfileRecords records,
            List<ProfileFieldChange> changes)
        {
            var user = records.User;
            var current = AccountProfileService.CurrentValues(records);
            var merged = new List<ProfileFieldChange>();

            var previous = await _profiles.PendingRequestAsync(user.Id);
            if (previous is not null)
            {
                var newFields = changes.Select(c => c.Field).ToHashSet();
                foreach (var kept in previous.Changes.Where(c => !newFields.Contains(c.Field)))
                {
                    var old = current.GetValueOrDefault(kept.Field, string.Empty);
                    if (!string.Equals(old, kept.NewValue ?? string.Empty, StringComparison.Ordinal))
                    {
                        merged.Add(kept with { OldValue = old });
                    }
                }

                previous.Status = ProfileChangeStatus.Cancelled;
                previous.ReviewedAt = AppClock.Now;
                previous.ReviewNote = "Replaced by a newer request.";
            }

            merged.AddRange(changes);

            var request = new ProfileChangeRequest
            {
                UserId = user.Id,
                UserName = user.FullName,
                UserEmail = user.Email ?? string.Empty,
                Role = records.Role,
                Changes = merged,
                Status = ProfileChangeStatus.Pending,
                RequestedAt = AppClock.Now
            };
            _context.ProfileChangeRequests.Add(request);

            ActivityLogWriter.Add(
                _context,
                User,
                "PUT",
                "/api/account/profile",
                "Requested a profile change",
                (previous is null
                    ? $"{user.FullName} ({user.Email}) asked HR to approve these changes:\n"
                    : $"{user.FullName} ({user.Email}) replaced change request #{previous.Id} and asked HR to approve these changes:\n")
                + ProfileFields.Describe(merged));

            await _profiles.NotifyHrAdminsAsync(
                "Profile change needs approval",
                $"{user.FullName} ({records.Role}) asked to change: {Fields(request)}.",
                ReviewLink);

            _profiles.Notify(
                user.Id,
                "Profile change sent for approval",
                $"Your changes to {Fields(request)} were sent to HR. They take effect once approved.");

            return request;
        }

        private static string Fields(ProfileChangeRequest request) =>
            string.Join(", ", request.Changes.Select(c => c.Label));

        /// <summary>POST: api/account/change-password</summary>
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword(
            [FromBody] ChangePasswordRequest request,
            [FromServices] JwtTokenService tokens)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            if (!string.Equals(request.NewPassword, request.ConfirmPassword, StringComparison.Ordinal))
            {
                return BadRequest(new { message = "New password and confirmation do not match." });
            }

            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized(new { message = "Session is no longer valid." });

            var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    message = string.Join(" ", result.Errors.Select(e => e.Description))
                });
            }

            // The temporary password is no longer needed once the user
            // has set their own password.
            if (!string.IsNullOrEmpty(user.TemporaryPassword))
            {
                user.TemporaryPassword = null;
                await _userManager.UpdateAsync(user);
            }

            // Changing the password rotated the security stamp, which signs out
            // every other device. Hand this device a fresh token so it stays in.
            var (token, expiresAt) = await tokens.CreateAsync(user);

            return Ok(new
            {
                message = "Password changed successfully. Other devices have been signed out.",
                token,
                expiresAt
            });
        }

        private async Task<AccountProfile> BuildProfileAsync(ApplicationUser user)
        {
            var records = await _profiles.LoadAsync(user);
            var values = AccountProfileService.CurrentValues(records);
            var editable = records.EditableFields;
            var intern = records.Intern;

            var pending = await _profiles.PendingRequestAsync(user.Id);

            // The latest decision from the past week, so the user sees the outcome.
            var since = AppClock.Now.AddDays(-7);
            var latestReview = await _context.ProfileChangeRequests
                .AsNoTracking()
                .Where(r => r.UserId == user.Id &&
                            (r.Status == ProfileChangeStatus.Approved || r.Status == ProfileChangeStatus.Rejected) &&
                            r.ReviewedAt >= since)
                .OrderByDescending(r => r.ReviewedAt)
                .FirstOrDefaultAsync();

            // Orientation and the hiring decision live on the original applicant record.
            var applicant = records.Applicant;
            var internRequest = records.InternRequest;

            // Added up from the time records, like the intern dashboard and certificates.
            // The stored Intern.HoursRendered is not refreshed on every punch.
            var hoursRendered = intern is null ? 0 : Math.Round(await _completion.RenderedHoursAsync(intern.Id), 2);

            var schoolOptions = records.IsIntern && intern is not null
                ? await _context.Schools.AsNoTracking().OrderBy(s => s.Name).Select(s => s.Name).ToArrayAsync()
                : Array.Empty<string>();

            return new AccountProfile
            {
                Id = user.Id,
                Email = user.Email ?? string.Empty,
                FirstName = user.FirstName,
                LastName = user.LastName,
                FullName = user.FullName,
                Office = values[ProfileFields.Office],
                Position = values[ProfileFields.Position],
                AvatarUrl = user.AvatarUrl,
                Roles = records.Roles.ToArray(),
                CreatedAt = user.CreatedAt,
                Values = values,
                EditableFields = editable.ToArray(),
                ApprovalFields = records.IsHrAdmin
                    ? Array.Empty<string>()
                    : editable.Where(ProfileFields.NeedsApproval.Contains).ToArray(),
                Intern = intern is null ? null : new InternRecordInfo
                {
                    Id = intern.Id,
                    ApplicantNo = intern.ApplicantNo,
                    FullName = intern.FullName,
                    Status = intern.Status,
                    Office = records.AssignedOffice,
                    Department = records.Department,
                    RequestId = internRequest?.Id,
                    RequestSupervisor = internRequest?.Signatory?.Name ?? string.Empty,
                    RequestSupervisorPosition = internRequest?.Signatory?.Position ?? string.Empty,
                    RequiredHours = intern.RequiredHours,
                    HoursRendered = hoursRendered,
                    HireDate = intern.HireDate,
                    StartDate = intern.StartDate,
                    EndDate = intern.EndDate,
                    DurationDays = intern.DurationDays,
                    ExcludeFriday = intern.ExcludeFriday,
                    Requirements = new Applicant { RequirementsCsv = intern.RequirementsCsv }.Requirements,
                    Remarks = intern.Remarks,
                    RequestNoLabel = internRequest is null
                        ? applicant?.RequestNoLabel ?? string.Empty
                        : $"#{internRequest.Id} - {records.Department}",
                    ApplicationDate = applicant?.CreatedAt,
                    ActionDate = applicant?.ActionDate,
                    OrientationDate = applicant?.OrientationDate,
                    OrientationTime = applicant?.OrientationTime ?? string.Empty,
                    OrientationOffice = applicant?.OrientationOffice ?? string.Empty,
                    OrientationConfirmed = applicant?.OrientationConfirmed ?? false
                },
                Signatory = records.Signatory is not { } s ? null : new SignatoryInfo
                {
                    Name = s.Name,
                    Position = s.Position,
                    Department = s.Department,
                    Email = s.Email,
                    ApprovalScope = SignatoryApprovalScope.Normalize(s.ApprovalScope)
                },
                EmailConfirmed = user.EmailConfirmed,
                IsApproved = user.IsApproved,
                SchoolOptions = schoolOptions,
                PendingRequest = pending is null ? null : ProfileChangeRequestDto.From(pending),
                LatestReview = latestReview is null || (pending is not null && pending.RequestedAt > latestReview.ReviewedAt)
                    ? null
                    : ProfileChangeRequestDto.From(latestReview)
            };
        }
    }

    public class AccountProfile
    {
        /// <summary>
        /// Bumped whenever the profile shape changes, so the page can tell when
        /// it is talking to an API that was not restarted (pages/account.vue: PROFILE_VERSION).
        /// </summary>
        public const int CurrentVersion = 3;

        public int Version { get; set; } = CurrentVersion;

        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Office { get; set; }
        public string? Position { get; set; }
        public string? AvatarUrl { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
        public DateTime CreatedAt { get; set; }

        /// <summary>Every profile field (see <see cref="ProfileFields"/>) with its saved value.</summary>
        public Dictionary<string, string> Values { get; set; } = new();

        /// <summary>Fields the user may change.</summary>
        public string[] EditableFields { get; set; } = Array.Empty<string>();

        /// <summary>Editable fields whose changes need HR approval. Empty for HR Admins.</summary>
        public string[] ApprovalFields { get; set; } = Array.Empty<string>();

        /// <summary>The intern's hiring record (read-only parts); null for staff.</summary>
        public InternRecordInfo? Intern { get; set; }

        /// <summary>The signatory directory entry linked to this account, if any.</summary>
        public SignatoryInfo? Signatory { get; set; }

        /// <summary>The user opened the activation link.</summary>
        public bool EmailConfirmed { get; set; }

        /// <summary>HR approved the account.</summary>
        public bool IsApproved { get; set; }

        /// <summary>Schools an intern may choose from.</summary>
        public string[] SchoolOptions { get; set; } = Array.Empty<string>();

        public ProfileChangeRequestDto? PendingRequest { get; set; }

        /// <summary>HR's latest decision on a request, if made in the past week.</summary>
        public ProfileChangeRequestDto? LatestReview { get; set; }

        /// <summary>Outcome of a save, for the page to show.</summary>
        public string? Message { get; set; }
    }

    public class InternRecordInfo
    {
        public int Id { get; set; }
        public string ApplicantNo { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        /// <summary>The office the intern reports to (the request supervisor's office).</summary>
        public string Office { get; set; } = string.Empty;
        /// <summary>The department that submitted the intern request.</summary>
        public string Department { get; set; } = string.Empty;
        public int? RequestId { get; set; }

        /// <summary>Signatory assigned to the intern request (the office's approving officer).</summary>
        public string RequestSupervisor { get; set; } = string.Empty;
        public string RequestSupervisorPosition { get; set; } = string.Empty;
        public int RequiredHours { get; set; }
        public double HoursRendered { get; set; }
        public DateTime? HireDate { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int DurationDays { get; set; }
        public bool ExcludeFriday { get; set; }

        /// <summary>The six applicant requirements, in the order the Applicants page lists them.</summary>
        public bool[] Requirements { get; set; } = Array.Empty<bool>();
        public string Remarks { get; set; } = string.Empty;
        public string RequestNoLabel { get; set; } = string.Empty;
        public DateTime? ApplicationDate { get; set; }
        public DateTime? ActionDate { get; set; }
        public DateTime? OrientationDate { get; set; }
        public string OrientationTime { get; set; } = string.Empty;
        public string OrientationOffice { get; set; } = string.Empty;
        public bool OrientationConfirmed { get; set; }
    }

    public class SignatoryInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Position { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string ApprovalScope { get; set; } = string.Empty;
    }

    public class UpdateProfileRequest
    {
        [Required, EmailAddress, StringLength(200)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string FirstName { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string LastName { get; set; } = string.Empty;

        [StringLength(150)]
        public string? Office { get; set; }

        [StringLength(150)]
        public string? Position { get; set; }

        /* Intern (applicant) details. Left out (null) means "not changed". */
        [StringLength(100)] public string? MiddleName { get; set; }
        [StringLength(10)] public string? Suffix { get; set; }
        [StringLength(50)] public string? ContactNumber { get; set; }
        [StringLength(300)] public string? HouseAddress { get; set; }
        [StringLength(200)] public string? SchoolName { get; set; }
        [StringLength(100)] public string? EducationLevel { get; set; }
        [StringLength(200)] public string? Program { get; set; }
        [StringLength(200)] public string? CoordName { get; set; }
        [StringLength(200)] public string? GuardianName { get; set; }
        [StringLength(50)] public string? GuardianContact { get; set; }

        public string? AvatarUrl { get; set; }

        public Dictionary<string, string?> ToValues() => new()
        {
            [ProfileFields.FirstName] = FirstName,
            [ProfileFields.MiddleName] = MiddleName,
            [ProfileFields.LastName] = LastName,
            [ProfileFields.Suffix] = Suffix,
            [ProfileFields.Email] = Email,
            // Office and position are optional for staff; null still means "not sent".
            [ProfileFields.Office] = Office,
            [ProfileFields.Position] = Position,
            [ProfileFields.ContactNumber] = ContactNumber,
            [ProfileFields.HouseAddress] = HouseAddress,
            [ProfileFields.SchoolName] = SchoolName,
            [ProfileFields.EducationLevel] = EducationLevel,
            [ProfileFields.Program] = Program,
            [ProfileFields.CoordName] = CoordName,
            [ProfileFields.GuardianName] = GuardianName,
            [ProfileFields.GuardianContact] = GuardianContact
        };
    }

    public class ChangePasswordRequest
    {
        [Required]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, StringLength(100, MinimumLength = 8)]
        public string NewPassword { get; set; } = string.Empty;

        [Required]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
