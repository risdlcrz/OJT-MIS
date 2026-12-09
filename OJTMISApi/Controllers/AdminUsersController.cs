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
    [ApiController]
    [Route("api/admin/users")]
    [Authorize(Roles = UserRoles.HRAdmin)]
    [Produces("application/json")]
    public class AdminUsersController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _email;
        private readonly AccountLockService _locks;
        private readonly ILogger<AdminUsersController> _logger;
        private readonly AccountProfileService _profiles;

        public AdminUsersController(
            UserManager<ApplicationUser> userManager,
            ApplicationDbContext context,
            IEmailService email,
            AccountLockService locks,
            ILogger<AdminUsersController> logger,
            AccountProfileService profiles)
        {
            _userManager = userManager;
            _context = context;
            _email = email;
            _locks = locks;
            _logger = logger;
            _profiles = profiles;
        }

        /// <summary>
        /// GET: api/admin/users?role=Intern&amp;search=...&amp;page=1&amp;pageSize=25
        /// With page, returns { items, total, page, pageSize, totalPages }; without it, a plain array.
        /// </summary>
        [HttpGet]
        [ProducesResponseType(typeof(PagedResult<AdminUserDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? role,
            [FromQuery] string? search,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            CancellationToken ct)
        {
            var roleFilter = role?.Trim();
            var filterRole = NormalizeRole(roleFilter);

            if (!string.IsNullOrWhiteSpace(roleFilter) &&
                !string.Equals(roleFilter, "all", StringComparison.OrdinalIgnoreCase) &&
                filterRole is null)
            {
                return BadRequest(new { message = $"Role must be one of: {string.Join(", ", UserRoles.All)}." });
            }

            IQueryable<ApplicationUser> users = _context.Users.AsNoTracking();

            // Filter by role in the database instead of loading every user first.
            if (filterRole is not null)
            {
                var normalized = filterRole.ToUpperInvariant();
                var roleIds = _context.Roles.Where(r => r.NormalizedName == normalized).Select(r => r.Id);
                users = users.Where(u => _context.UserRoles.Any(ur => ur.UserId == u.Id && roleIds.Contains(ur.RoleId)));
            }

            users = ListQueries.Users(users, search);

            if (page is null)
            {
                var all = await users.ToListAsync(ct);
                return Ok(await ToDtosAsync(all, ct));
            }

            var paged = await users.ToPagedAsync(page, pageSize, ct);
            var items = await ToDtosAsync(paged.Items, ct);
            return Ok(new PagedResult<AdminUserDto>(items, paged.Total, paged.Page, paged.PageSize));
        }

        /// <summary>Loads the roles of all the given users in one query, not one query per user.</summary>
        private async Task<List<AdminUserDto>> ToDtosAsync(IReadOnlyList<ApplicationUser> users, CancellationToken ct)
        {
            var ids = users.Select(u => u.Id).ToList();

            var pairs = await (
                    from ur in _context.UserRoles
                    join r in _context.Roles on ur.RoleId equals r.Id
                    where ids.Contains(ur.UserId)
                    select new { ur.UserId, r.Name })
                .ToListAsync(ct);

            var rolesByUser = pairs
                .Where(p => p.Name != null)
                .GroupBy(p => p.UserId)
                .ToDictionary(g => g.Key, g => g.Select(p => p.Name!).ToList());

            return users
                .Select(u => ToDto(u, rolesByUser.TryGetValue(u.Id, out var roles) ? roles : new List<string>()))
                .ToList();
        }

        /// <summary>GET: api/admin/users/available-people</summary>
        [HttpGet("available-people")]
        public async Task<ActionResult<IEnumerable<object>>> GetAvailablePeople()
        {
            var existingEmails = await _userManager.Users
                .Where(u => u.Email != null)
                .Select(u => u.Email!.ToLower())
                .ToListAsync();

            var emailSet = existingEmails.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var interns = await _context.Interns.AsNoTracking()
                .Where(i => i.Email != null && i.Email != "")
                .OrderBy(i => i.FullName)
                .ToListAsync();

            var internPeople = interns
                .Where(i => !emailSet.Contains(i.Email.ToLower()))
                .Select(i => new
                {
                    source = "Intern",
                    id = i.Id,
                    fullName = i.FullName,
                    email = i.Email,
                    office = i.ApplicantOffice,
                    position = string.Empty,
                    role = UserRoles.Intern
                });

            var signatories = await _context.Signatories.AsNoTracking()
                .Where(s => s.Email != null && s.Email != "")
                .OrderBy(s => s.Name)
                .ToListAsync();

            var signatoryPeople = signatories
                .Where(s => !emailSet.Contains(s.Email.ToLower()))
                .Select(s => new
                {
                    source = "Signatory",
                    id = s.Id,
                    fullName = s.Name,
                    email = s.Email,
                    office = s.Department,
                    position = s.Position,
                    role = UserRoles.Supervisor
                });

            return Ok(internPeople.Concat(signatoryPeople).OrderBy(p => p.fullName).ToList());
        }

        /// <summary>POST: api/admin/users</summary>
        [HttpPost]
        public async Task<ActionResult<AdminUserDto>> Create(
            [FromBody] CreateAdminUserRequest request,
            [FromServices] AccountProvisioningService accounts)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var role = NormalizeRole(request.Role);
            if (role is null)
            {
                return BadRequest(new { message = $"Role must be one of: {string.Join(", ", UserRoles.All)}." });
            }

            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new { message = "HR cannot set a password directly. A temporary password is emailed to the user." });
            }

            var result = await accounts.CreateAsync(
                request.Email, request.FirstName, request.LastName, request.Office, role,
                rollbackIfEmailFails: true,
                position: request.Position);

            return result.Status switch
            {
                ProvisionStatus.Created =>
                    Created($"/api/admin/users/{result.User!.Id}", ToDto(result.User, new[] { role })),
                ProvisionStatus.AlreadyExists =>
                    Conflict(new { message = "That email is already registered." }),
                ProvisionStatus.RolledBack =>
                    StatusCode(StatusCodes.Status503ServiceUnavailable, new
                    {
                        message = "The account was not created because the activation email could not be sent."
                    }),
                _ => BadRequest(new { message = result.Error ?? "The account could not be created." })
            };
        }

        /// <summary>PUT: api/admin/users/{id}</summary>
        [HttpPut("{id}")]
        public async Task<ActionResult<AdminUserDto>> Update(string id, [FromBody] UpdateAdminUserRequest request)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var user = await _userManager.FindByIdAsync(id);
            if (user is null)
            {
                return NotFound(new { message = $"User with id {id} was not found." });
            }

            var role = NormalizeRole(request.Role);
            if (role is null)
            {
                return BadRequest(new { message = $"Role must be one of: {string.Join(", ", UserRoles.All)}." });
            }

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (user.Id == currentUserId && !string.Equals(role, UserRoles.HRAdmin, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "You cannot remove your own HR Admin access." });
            }

            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new { message = "HR cannot change a password directly. The user can reset it from Forgot Password or Account > Security." });
            }

            var email = request.Email.Trim();

            if (!string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase))
            {
                var existing = await _userManager.FindByEmailAsync(email);
                if (existing is not null && existing.Id != user.Id)
                {
                    return Conflict(new { message = "That email is already registered." });
                }
            }

            // HR's edits apply right away, and also reach the intern record and
            // linked signatory so those stay matched to the account.
            var records = await _profiles.LoadAsync(user);
            var fields = new List<string> { ProfileFields.FirstName, ProfileFields.LastName, ProfileFields.Email, ProfileFields.Position };
            var office = request.Office?.Trim() ?? string.Empty;
            var officeChange = (ProfileFieldChange?)null;

            if (records.IsIntern && records.Intern is not null)
            {
                // An intern's office in the profile is the one assigned at hiring;
                // this form sets only the account's own office field.
                var oldOffice = user.Office?.Trim() ?? string.Empty;
                if (!string.Equals(oldOffice, office, StringComparison.Ordinal))
                {
                    officeChange = new ProfileFieldChange(ProfileFields.Office, "Account Office", oldOffice, office);
                }
            }
            else
            {
                fields.Add(ProfileFields.Office);
            }

            var changes = AccountProfileService.Diff(records, new Dictionary<string, string?>
            {
                [ProfileFields.FirstName] = request.FirstName,
                [ProfileFields.LastName] = request.LastName,
                [ProfileFields.Email] = email,
                [ProfileFields.Office] = office,
                [ProfileFields.Position] = request.Position
            }, fields);

            if (await _profiles.ValidateAsync(records, changes) is { } problem)
            {
                return BadRequest(new { message = problem });
            }

            _profiles.Apply(records, changes);
            if (officeChange is not null)
            {
                user.Office = office.Length == 0 ? null : office;
                changes.Add(officeChange);
            }

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
            {
                return BadRequest(new
                {
                    message = string.Join(" ", updateResult.Errors.Select(e => e.Description))
                });
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            if (!currentRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            {
                // Add the new role before removing the old one, so the account
                // is never left without a role if something fails.
                var addResult = await _userManager.AddToRoleAsync(user, role);
                if (!addResult.Succeeded)
                {
                    return BadRequest(new
                    {
                        message = string.Join(" ", addResult.Errors.Select(e => e.Description))
                    });
                }

                var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                if (!removeResult.Succeeded)
                {
                    return BadRequest(new
                    {
                        message = string.Join(" ", removeResult.Errors.Select(e => e.Description))
                    });
                }

                changes.Add(new ProfileFieldChange("role", "Role", string.Join(", ", currentRoles), role));
            }

            if (changes.Count > 0)
            {
                ActivityLogWriter.Add(
                    _context,
                    User,
                    "PUT",
                    $"/api/admin/users/{id}",
                    "Updated a user account",
                    $"Updated the account of {user.FullName} ({user.Email}):\n{ProfileFields.Describe(changes)}");
                await _context.SaveChangesAsync();
            }

            var roles = await _userManager.GetRolesAsync(user);
            return Ok(ToDto(user, roles));
        }

        /// <summary>
        /// POST: api/admin/users/{id}/approve
        /// HR side of the two-step verification for self-registered accounts.
        /// The user still has to verify their email before signing in.
        /// </summary>
        [HttpPost("{id}/approve")]
        public async Task<ActionResult<AdminUserDto>> Approve(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user is null)
            {
                return NotFound(new { message = $"User with id {id} was not found." });
            }

            if (!user.IsApproved)
            {
                user.IsApproved = true;
                var result = await _userManager.UpdateAsync(user);
                if (!result.Succeeded)
                {
                    return BadRequest(new { message = string.Join(" ", result.Errors.Select(e => e.Description)) });
                }

                ActivityLogWriter.Add(
                    _context,
                    User,
                    "POST",
                    $"/api/admin/users/{id}/approve",
                    "Approved a user account",
                    $"Approved the account of {user.Email}.");
                await _context.SaveChangesAsync();
            }

            var roles = await _userManager.GetRolesAsync(user);
            return Ok(ToDto(user, roles));
        }

        /// <summary>
        /// POST: api/admin/users/{id}/password-reset
        /// HR cannot choose the new password. A reset link is emailed instead.
        /// </summary>
        [HttpPost("{id}/password-reset")]
        public async Task<IActionResult> SendPasswordReset(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user is null)
            {
                return NotFound(new { message = $"User with id {id} was not found." });
            }

            if (string.IsNullOrWhiteSpace(user.Email))
            {
                return BadRequest(new { message = "This account has no email address to send a reset link to." });
            }

            if (AccountLockService.IsLocked(user))
            {
                return LockedAccount(user, "Unlock the account before sending a password reset link.");
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            try
            {
                await _email.SendPasswordResetLinkAsync(user.Email, user.FullName, token);
            }
            catch (Exception ex)
            {
                // Mail-provider errors stay in the server log.
                _logger.LogError(ex, "Could not email a password reset link to user {UserId}.", user.Id);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "The password reset email could not be sent. Please try again later."
                });
            }

            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                $"/api/admin/users/{id}/password-reset",
                "Emailed a password reset link",
                $"Sent a password reset link to {user.Email}.");
            await _context.SaveChangesAsync();

            return Ok(new { message = $"A password reset link was emailed to {user.Email}." });
        }

        /// <summary>
        /// POST: api/admin/users/{id}/lock
        /// Locks an account: sign-in is refused and open sessions end on their
        /// next request. HR cannot lock their own account.
        /// </summary>
        [HttpPost("{id}/lock")]
        public async Task<ActionResult<AdminUserDto>> Lock(string id, [FromBody] LockUserRequest request)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var user = await _userManager.FindByIdAsync(id);
            if (user is null)
            {
                return NotFound(new { message = $"User with id {id} was not found." });
            }

            if (user.Id == User.FindFirstValue(ClaimTypes.NameIdentifier))
            {
                return BadRequest(new { message = "You cannot lock your own account." });
            }

            if (AccountLockService.IsLocked(user))
            {
                return Conflict(new { message = $"{user.Email} is already locked." });
            }

            var reason = request.Reason.Trim();
            if (!await _locks.LockByAdminAsync(user, reason, User))
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = SafeErrors.Server });
            }

            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                $"/api/admin/users/{id}/lock",
                "Locked a user account",
                $"Locked the account of {user.Email}. Reason: {reason}");
            await _context.SaveChangesAsync();

            var roles = await _userManager.GetRolesAsync(user);
            return Ok(ToDto(user, roles));
        }

        /// <summary>
        /// POST: api/admin/users/{id}/unlock
        /// Lifts a lock (by HR or after 5 failed sign-ins) and clears the
        /// failed-attempt counter. Sessions from before the lock stay ended.
        /// </summary>
        [HttpPost("{id}/unlock")]
        public async Task<ActionResult<AdminUserDto>> Unlock(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user is null)
            {
                return NotFound(new { message = $"User with id {id} was not found." });
            }

            if (!AccountLockService.IsLocked(user) && user.LockedAt is null)
            {
                return Conflict(new { message = $"{user.Email} is not locked." });
            }

            var previousReason = user.LockReason;
            if (!await _locks.UnlockAsync(user))
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = SafeErrors.Server });
            }

            ActivityLogWriter.Add(
                _context,
                User,
                "POST",
                $"/api/admin/users/{id}/unlock",
                "Unlocked a user account",
                string.IsNullOrWhiteSpace(previousReason)
                    ? $"Unlocked the account of {user.Email}."
                    : $"Unlocked the account of {user.Email} (was locked: {previousReason}).");
            await _context.SaveChangesAsync();

            var roles = await _userManager.GetRolesAsync(user);
            return Ok(ToDto(user, roles));
        }

        /// <summary>403 for an HR action that a locked account may not receive.</summary>
        private ObjectResult LockedAccount(ApplicationUser user, string action)
        {
            var reason = string.IsNullOrWhiteSpace(user.LockReason) ? "No reason recorded." : user.LockReason.Trim();
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                code = AccountLockService.LockedCode,
                message = $"{user.Email} is locked. Reason: {reason} {action}",
                lockReason = user.LockReason
            });
        }

        private static AdminUserDto ToDto(ApplicationUser user, IEnumerable<string> roles)
        {
            return new AdminUserDto
            {
                Id = user.Id,
                Email = user.Email ?? string.Empty,
                FirstName = user.FirstName,
                LastName = user.LastName,
                FullName = user.FullName,
                Office = user.Office,
                Position = user.Position,
                AvatarUrl = user.AvatarUrl,
                EmailConfirmed = user.EmailConfirmed,
                IsApproved = user.IsApproved,
                Roles = roles.ToArray(),
                CreatedAt = user.CreatedAt,
                IsLocked = AccountLockService.IsLocked(user),
                LockedAt = user.LockedAt,
                LockedByName = user.LockedByName,
                LockReason = user.LockReason,
                FailedSignInAttempts = user.AccessFailedCount
            };
        }

        /// <summary>
        /// Returns the canonical role name, or null when the value is not a
        /// supported role. A null ("all") is treated as "no filter".
        /// </summary>
        private static string? NormalizeRole(string? role)
        {
            if (string.IsNullOrWhiteSpace(role)) return null;
            if (string.Equals(role.Trim(), "all", StringComparison.OrdinalIgnoreCase)) return null;

            return UserRoles.All.FirstOrDefault(
                candidate => string.Equals(candidate, role.Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }

    public class AdminUserDto
    {
        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Office { get; set; }

        [StringLength(150)]
        public string? Position { get; set; }
        public string? AvatarUrl { get; set; }
        public bool EmailConfirmed { get; set; }
        public bool IsApproved { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
        public DateTime CreatedAt { get; set; }

        public bool IsLocked { get; set; }
        public DateTime? LockedAt { get; set; }

        /// <summary>HR admin who locked the account, or "System" after 5 failed sign-ins.</summary>
        public string? LockedByName { get; set; }
        public string? LockReason { get; set; }

        /// <summary>Failed sign-ins since the last successful one (the account locks at 5).</summary>
        public int FailedSignInAttempts { get; set; }
    }

    public class LockUserRequest
    {
        [Required(ErrorMessage = "Enter a reason for locking this account.")]
        [StringLength(500, MinimumLength = 3, ErrorMessage = "The reason must be 3 to 500 characters.")]
        public string Reason { get; set; } = string.Empty;
    }

    public class CreateAdminUserRequest
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string FirstName { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string LastName { get; set; } = string.Empty;

        [StringLength(150)]
        public string? Office { get; set; }

        [StringLength(150)]
        public string? Position { get; set; }

        [Required]
        public string Role { get; set; } = string.Empty;

        /// <summary>Ignored. HR cannot choose a password; one is emailed instead.</summary>
        public string? Password { get; set; }
    }

    public class UpdateAdminUserRequest
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string FirstName { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string LastName { get; set; } = string.Empty;

        [StringLength(150)]
        public string? Office { get; set; }

        [StringLength(150)]
        public string? Position { get; set; }

        [Required]
        public string Role { get; set; } = string.Empty;

        /// <summary>Not accepted. Password changes go through Forgot Password or Account > Security.</summary>
        public string? Password { get; set; }
    }
}
