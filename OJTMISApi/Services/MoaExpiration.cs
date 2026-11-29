using OJTMISApi.Models;

namespace OJTMISApi.Services
{
    /// <summary>
    /// The one rule for how close a school's MOA (Memorandum of Agreement) is
    /// to expiring. The API sends the result with every school
    /// (<see cref="School.MoaState"/>), so the web app never works it out on
    /// its own and both sides always agree.
    /// </summary>
    public static class MoaExpiration
    {
        /// <summary>
        /// An MOA is "Expiring Soon" when it expires within this many days
        /// (today counts as day 0). Change it here to move the warning window.
        /// </summary>
        public const int ExpiringSoonDays = 30;

        public const string Active = "Active";
        public const string ExpiringSoon = "Expiring Soon";
        public const string Expired = "Expired";

        /// <summary>Days from today (office time) to the expiry date; negative once expired.</summary>
        public static int? DaysRemaining(DateTime? expiry, DateTime today) =>
            expiry is DateTime date ? (int)(date.Date - today.Date).TotalDays : null;

        /// <summary>
        /// Active, Expiring Soon or Expired; null when the school has no
        /// expiry date on file.
        /// The MOA still holds on its expiry date and expires the day after.
        /// </summary>
        public static string? Classify(DateTime? expiry, DateTime today)
        {
            var days = DaysRemaining(expiry, today);
            if (days is null) return null;
            if (days < 0) return Expired;
            return days <= ExpiringSoonDays ? ExpiringSoon : Active;
        }

        public static bool IsExpired(School? school) =>
            school is not null && Classify(school.MoaExpiry, AppClock.Today) == Expired;

        /// <summary>Message returned when HR tries to accept or hire an intern from this school.</summary>
        public static string BlockedMessage(School school) =>
            $"Cannot accept intern. The MOA for {school.Name} expired on " +
            $"{school.MoaExpiry:MMMM d, yyyy}. Please renew the MOA before accepting interns from this institution.";
    }
}
