using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ApplicationDbContext _context;
        private readonly UploadOptions _uploads;
        private readonly AvatarStore _avatars;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            ApplicationDbContext context,
            IOptions<UploadOptions> uploads,
            AvatarStore avatars)
        {
            _userManager = userManager;
            _context = context;
            _uploads = uploads.Value;
            _avatars = avatars;
        }

        /// <summary>GET: api/account/profile</summary>
        [HttpGet("profile")]
        public async Task<ActionResult<AccountProfile>> GetProfile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized(new { message = "Session is no longer valid." });

            return Ok(await BuildProfileAsync(user));
        }

        /// <summary>PUT: api/account/profile</summary>
        [HttpPut("profile")]
        [UploadRequestLimit(nameof(UploadOptions.Avatar))]
        public async Task<ActionResult<AccountProfile>> UpdateProfile([FromBody] UpdateProfileRequest request)
        {
            if (!ModelState.IsValid) return ValidationProblem(ModelState);

            var user = await _userManager.GetUserAsync(User);
            if (user is null) return Unauthorized(new { message = "Session is no longer valid." });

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

            var email = request.Email.Trim();

            if (!string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase))
            {
                var existing = await _userManager.FindByEmailAsync(email);
                if (existing is not null && existing.Id != user.Id)
                {
                    return Conflict(new { message = "That email is already registered." });
                }

                // Email is also the username in this application.
                user.Email = email;
                user.UserName = email;
            }

            var oldAvatarUrl = user.AvatarUrl;
            var newAvatarUrl = isNewAvatar
                ? await _avatars.SaveDataUrlAsync(submittedAvatar!, HttpContext.RequestAborted)
                : submittedAvatar;

            user.FirstName = request.FirstName.Trim();
            user.LastName = request.LastName.Trim();
            user.Office = string.IsNullOrWhiteSpace(request.Office) ? null : request.Office.Trim();
            user.AvatarUrl = newAvatarUrl;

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

            ActivityLogWriter.Add(
                _context,
                User,
                "PUT",
                "/api/account/profile",
                "Updated account profile",
                avatarChanged
                    ? $"Updated the profile picture for {user.FullName}."
                    : $"Updated the profile for {user.FullName}.");

            await AddAccountNotificationAsync(user.Id, avatarChanged);

            return Ok(await BuildProfileAsync(user));
        }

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

        /// <summary>
        /// Records an "Update" notification in the Account module after a
        /// successful profile save. Saved through the same DbContext so the
        /// bell's normal notification query sees it immediately.
        /// </summary>
        private async Task AddAccountNotificationAsync(string userId, bool avatarChanged)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = userId,
                Title = "Account updated",
                Message = avatarChanged
                    ? "Your account profile picture was successfully updated."
                    : "Your account profile was successfully updated.",
                Module = "Account",
                IsRead = false,
                CreatedAt = AppClock.Now
            });

            await _context.SaveChangesAsync();
        }

        private async Task<AccountProfile> BuildProfileAsync(ApplicationUser user)
        {
            var roles = await _userManager.GetRolesAsync(user);

            return new AccountProfile
            {
                Id = user.Id,
                Email = user.Email ?? string.Empty,
                FirstName = user.FirstName,
                LastName = user.LastName,
                FullName = user.FullName,
                Office = user.Office,
                AvatarUrl = user.AvatarUrl,
                Roles = roles.ToArray(),
                CreatedAt = user.CreatedAt
            };
        }
    }

    public class AccountProfile
    {
        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string FirstName { get; set; } = string.Empty;
        public string LastName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Office { get; set; }
        public string? AvatarUrl { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
        public DateTime CreatedAt { get; set; }
    }

    public class UpdateProfileRequest
    {
        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string FirstName { get; set; } = string.Empty;

        [Required, StringLength(50, MinimumLength = 2)]
        public string LastName { get; set; } = string.Empty;

        [StringLength(150)]
        public string? Office { get; set; }

        public string? AvatarUrl { get; set; }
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
