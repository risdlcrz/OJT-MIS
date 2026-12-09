using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace OJTMISApi.Models
{
    /// <summary>Review states for a <see cref="ProfileChangeRequest"/>.</summary>
    public static class ProfileChangeStatus
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";

        /// <summary>Withdrawn by the user, or replaced by a newer request from them.</summary>
        public const string Cancelled = "Cancelled";

        public static readonly string[] All = { Pending, Approved, Rejected, Cancelled };
    }

    /// <summary>One field of a profile change: its old and requested value.</summary>
    public sealed record ProfileFieldChange(string Field, string Label, string? OldValue, string? NewValue);

    /// <summary>
    /// Changes to important account details (name, email, office, position,
    /// school) that a Supervisor or Intern asked for. Nothing changes until
    /// an HR Admin approves the request.
    /// </summary>
    public class ProfileChangeRequest
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        [Key]
        public int Id { get; set; }

        [Required, StringLength(450)]
        public string UserId { get; set; } = string.Empty;

        [ForeignKey(nameof(UserId))]
        public ApplicationUser? User { get; set; }

        /// <summary>Name and email when requested, so the list still reads well if they change later.</summary>
        [Required, StringLength(200)]
        public string UserName { get; set; } = string.Empty;

        [StringLength(256)]
        public string UserEmail { get; set; } = string.Empty;

        [Required, StringLength(20)]
        public string Role { get; set; } = string.Empty;

        /// <summary>The requested changes as JSON. Use <see cref="Changes"/>.</summary>
        [Required]
        public string ChangesJson { get; set; } = "[]";

        [NotMapped]
        public List<ProfileFieldChange> Changes
        {
            get => JsonSerializer.Deserialize<List<ProfileFieldChange>>(ChangesJson, Json) ?? new();
            set => ChangesJson = JsonSerializer.Serialize(value ?? new(), Json);
        }

        [Required, StringLength(20)]
        public string Status { get; set; } = ProfileChangeStatus.Pending;

        public DateTime RequestedAt { get; set; } = AppClock.Now;

        [StringLength(450)]
        public string? ReviewedById { get; set; }

        [StringLength(200)]
        public string? ReviewedByName { get; set; }

        public DateTime? ReviewedAt { get; set; }

        /// <summary>HR's reason when rejecting.</summary>
        [StringLength(500)]
        public string? ReviewNote { get; set; }
    }
}
