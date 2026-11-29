using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using OJTMISApi.Services;

namespace OJTMISApi.Models
{
    /// <summary>
    /// Represents a school that interns can be assigned to.
    /// </summary>
    public class School
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "School name is required.")]
        [StringLength(200, ErrorMessage = "School name cannot exceed 200 characters.")]
        public string Name { get; set; } = string.Empty;

        [StringLength(20, ErrorMessage = "Abbreviation cannot exceed 20 characters.")]
        public string Abbreviation { get; set; } = string.Empty;

        [Required(ErrorMessage = "Address is required.")]
        [StringLength(500, ErrorMessage = "Address cannot exceed 500 characters.")]
        public string Address { get; set; } = string.Empty;

        public List<string> CollegeCourses { get; set; } = new();

        public List<string> SeniorHighSchoolStrands { get; set; } = new();

        /// <summary>
        /// MOA (Memorandum of Agreement) status.
        /// </summary>
        public bool MoaStatus { get; set; } = false;

        /// <summary>
        /// MOA expiry date.
        /// </summary>
        public DateTime? MoaExpiry { get; set; }

        /// <summary>
        /// "Active", "Expiring Soon" or "Expired", from <see cref="MoaExpiry"/>
        /// and today's date; null when there is no expiry date. Not stored.
        /// </summary>
        [NotMapped]
        public string? MoaState => MoaExpiration.Classify(MoaExpiry, AppClock.Today);

        /// <summary>Days until <see cref="MoaExpiry"/> (negative once expired). Not stored.</summary>
        [NotMapped]
        public int? MoaDaysRemaining => MoaExpiration.DaysRemaining(MoaExpiry, AppClock.Today);

        public DateTime CreatedAt { get; set; } = AppClock.Now;

        public DateTime UpdatedAt { get; set; } = AppClock.Now;
    }
}
