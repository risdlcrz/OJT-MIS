using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Data;
using OJTMISApi.Models;

namespace OJTMISApi.Services
{
    /// <summary>
    /// The account details a user can see and change in Account settings, and
    /// which of them are important enough to need HR approval.
    /// </summary>
    public static class ProfileFields
    {
        public const string FirstName = "firstName";
        public const string MiddleName = "middleName";
        public const string LastName = "lastName";
        public const string Suffix = "suffix";
        public const string Email = "email";
        public const string Office = "office";
        public const string Position = "position";
        public const string ContactNumber = "contactNumber";
        public const string HouseAddress = "houseAddress";
        public const string SchoolName = "schoolName";
        public const string EducationLevel = "educationLevel";
        public const string Program = "program";
        public const string CoordName = "coordName";
        public const string GuardianName = "guardianName";
        public const string GuardianContact = "guardianContact";

        private sealed record Definition(string Label, int MaxLength, bool Required = false);

        private static readonly Dictionary<string, Definition> Definitions = new()
        {
            [FirstName] = new("First Name", 50, Required: true),
            [MiddleName] = new("Middle Name", 100),
            [LastName] = new("Last Name", 50, Required: true),
            [Suffix] = new("Suffix", 10),
            [Email] = new("Email", 200, Required: true),
            [Office] = new("Office", 150),
            [Position] = new("Position", 150),
            [ContactNumber] = new("Contact Number", 50),
            [HouseAddress] = new("House Address", 300),
            [SchoolName] = new("School", 200),
            [EducationLevel] = new("Course / Strand", 100),
            [Program] = new("Program", 200),
            [CoordName] = new("School Coordinator", 200),
            [GuardianName] = new("Guardian Name", 200),
            [GuardianContact] = new("Guardian Contact", 50)
        };

        /// <summary>
        /// Identity, assignment and school details. A Supervisor or Intern who
        /// changes one of these creates a request that an HR Admin must approve.
        /// Contact details (phone, address, guardian) change right away.
        /// </summary>
        public static readonly IReadOnlySet<string> NeedsApproval = new HashSet<string>
        {
            FirstName, MiddleName, LastName, Suffix, Email, Office, Position,
            SchoolName, EducationLevel, Program, CoordName
        };

        /// <summary>
        /// The fields a user may change on their own profile. An intern's office
        /// comes from hiring and is not changed here; staff have no applicant record.
        /// </summary>
        public static IReadOnlyList<string> EditableFor(bool isIntern, bool hasInternRecord)
        {
            if (!isIntern) return new[] { FirstName, LastName, Email, Office, Position };
            if (!hasInternRecord) return new[] { FirstName, LastName, Email };

            return new[]
            {
                FirstName, MiddleName, LastName, Suffix, Email,
                ContactNumber, HouseAddress,
                SchoolName, EducationLevel, Program, CoordName,
                GuardianName, GuardianContact
            };
        }

        public static string Label(string field) =>
            Definitions.TryGetValue(field, out var d) ? d.Label : field;

        /// <summary>Checks one new value. Returns the problem, or null when it is fine.</summary>
        public static string? Check(string field, string value)
        {
            if (!Definitions.TryGetValue(field, out var d)) return $"{field} cannot be changed here.";
            if (d.Required && value.Length == 0) return $"{d.Label} is required.";
            if (value.Length > d.MaxLength) return $"{d.Label} cannot exceed {d.MaxLength} characters.";
            if (field is FirstName or LastName && value.Length < 2) return $"{d.Label} must be at least 2 characters.";
            if (field == Email && !new EmailAddressAttribute().IsValid(value)) return "Enter a valid email address.";
            return null;
        }

        /// <summary>One line per field: <c>Email: "old" → "new"</c>. Used in activity logs.</summary>
        public static string Describe(IEnumerable<ProfileFieldChange> changes) =>
            string.Join("\n", changes.Select(c => $"{c.Label}: {Quote(c.OldValue)} → {Quote(c.NewValue)}"));

        private static string Quote(string? value) =>
            string.IsNullOrEmpty(value) ? "(blank)" : $"\"{value}\"";
    }

    /// <summary>An account with the records that hold the rest of its details.</summary>
    public sealed class ProfileRecords
    {
        public required ApplicationUser User { get; init; }
        public required IReadOnlyList<string> Roles { get; init; }

        /// <summary>The intern record copied from the applicant at hiring; null for staff.</summary>
        public Intern? Intern { get; init; }

        /// <summary>The signatory directory entry linked to a Supervisor or HR Admin account.</summary>
        public Signatory? Signatory { get; init; }

        /// <summary>The original applicant record the intern was hired from.</summary>
        public Applicant? Applicant { get; init; }

        /// <summary>The intern request (office opening) the intern was hired under, with its signatory.</summary>
        public InternRequest? InternRequest { get; init; }

        /// <summary>
        /// The department that submitted the intern request the intern was hired
        /// under. Falls back to the office copied at hiring when the request no
        /// longer exists.
        /// </summary>
        public string Department
        {
            get
            {
                if (InternRequest is { } r)
                {
                    var name = r.OfficeName?.Trim() ?? string.Empty;
                    var code = r.OfficeCode?.Trim() ?? string.Empty;
                    if (name.Length > 0) return name;
                    if (code.Length > 0) return code;
                }

                var copied = Intern?.ApplicantOffice?.Trim();
                if (!string.IsNullOrEmpty(copied)) return copied;
                return Applicant?.ApplicantOffice?.Trim() ?? string.Empty;
            }
        }

        /// <summary>
        /// The office the intern reports to: the office of the supervisor
        /// (signatory) assigned to the intern request, or the requesting
        /// department when the request has none.
        /// </summary>
        public string AssignedOffice
        {
            get
            {
                var supervisorOffice = InternRequest?.Signatory?.User?.Office?.Trim();
                if (!string.IsNullOrEmpty(supervisorOffice)) return supervisorOffice;

                var signatoryDepartment = InternRequest?.Signatory?.Department?.Trim();
                if (!string.IsNullOrEmpty(signatoryDepartment)) return signatoryDepartment;

                return Department;
            }
        }

        public bool IsHrAdmin => Roles.Contains(UserRoles.HRAdmin);
        public bool IsIntern => !IsHrAdmin && !Roles.Contains(UserRoles.Supervisor) && Roles.Contains(UserRoles.Intern);
        public string Role => IsHrAdmin ? UserRoles.HRAdmin : Roles.Contains(UserRoles.Supervisor) ? UserRoles.Supervisor : UserRoles.Intern;

        public IReadOnlyList<string> EditableFields => ProfileFields.EditableFor(IsIntern, Intern is not null);
    }

    /// <summary>
    /// Reads and changes account details across the records that hold them:
    /// the login account, the intern record (copied from the applicant) and the
    /// linked signatory. Callers save the DbContext (UserManager.UpdateAsync does).
    /// </summary>
    public sealed class AccountProfileService
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public AccountProfileService(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public async Task<ProfileRecords> LoadAsync(ApplicationUser user)
        {
            var roles = (await _userManager.GetRolesAsync(user)).ToList();

            Intern? intern = null;
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                var key = user.Email.Trim().ToLower();
                intern = await _context.Interns
                    .Where(i => i.Email != null && i.Email.ToLower() == key)
                    .OrderByDescending(i => i.Status == "Hired")
                    .ThenByDescending(i => i.EndDate)
                    .FirstOrDefaultAsync();
            }

            var signatory = await _context.Signatories
                .Where(s => s.UserId == user.Id)
                .OrderBy(s => s.Id)
                .FirstOrDefaultAsync();

            Applicant? applicant = null;
            InternRequest? internRequest = null;
            if (intern is not null)
            {
                applicant = intern.ApplicantId is int applicantId
                    ? await _context.Applicants.AsNoTracking().FirstOrDefaultAsync(a => a.Id == applicantId)
                    : null;

                // The request the intern was hired under: the intern's own link
                // first, then the one recorded on the applicant at hiring.
                var requestId = intern.RequestId ?? applicant?.RequestNo;
                if (requestId is int id)
                {
                    internRequest = await _context.InternRequests
                        .AsNoTracking()
                        .Include(r => r.Signatory)
                            .ThenInclude(s => s!.User)
                        .FirstOrDefaultAsync(r => r.Id == id);
                }
            }

            return new ProfileRecords
            {
                User = user,
                Roles = roles,
                Intern = intern,
                Signatory = signatory,
                Applicant = applicant,
                InternRequest = internRequest
            };
        }

        /// <summary>The value of every profile field, as currently saved.</summary>
        public static Dictionary<string, string> CurrentValues(ProfileRecords p)
        {
            var u = p.User;
            var i = p.Intern;

            static string Pick(string? first, string? fallback) =>
                (string.IsNullOrWhiteSpace(first) ? fallback : first)?.Trim() ?? string.Empty;

            return new Dictionary<string, string>
            {
                [ProfileFields.FirstName] = Pick(i?.FirstName, u.FirstName),
                [ProfileFields.MiddleName] = i?.MiddleName?.Trim() ?? string.Empty,
                [ProfileFields.LastName] = Pick(i?.LastName, u.LastName),
                [ProfileFields.Suffix] = i?.Suffix?.Trim() ?? string.Empty,
                [ProfileFields.Email] = u.Email?.Trim() ?? string.Empty,
                [ProfileFields.Office] = p.IsIntern && i is not null
                    ? Pick(p.AssignedOffice, u.Office)
                    : Pick(u.Office, p.Signatory?.Department),
                [ProfileFields.Position] = Pick(u.Position, p.Signatory?.Position),
                [ProfileFields.ContactNumber] = i?.ContactNumber?.Trim() ?? string.Empty,
                [ProfileFields.HouseAddress] = i?.HouseAddress?.Trim() ?? string.Empty,
                [ProfileFields.SchoolName] = Pick(i?.SchoolName, i?.School),
                [ProfileFields.EducationLevel] = i?.EducationLevel?.Trim() ?? string.Empty,
                [ProfileFields.Program] = i?.Program?.Trim() ?? string.Empty,
                [ProfileFields.CoordName] = i?.CoordName?.Trim() ?? string.Empty,
                [ProfileFields.GuardianName] = i?.GuardianName?.Trim() ?? string.Empty,
                [ProfileFields.GuardianContact] = i?.GuardianContact?.Trim() ?? string.Empty
            };
        }

        /// <summary>
        /// The submitted values that differ from the saved ones, limited to
        /// <paramref name="fields"/>. A field left out (null) is not changed.
        /// </summary>
        public static List<ProfileFieldChange> Diff(
            ProfileRecords p,
            IReadOnlyDictionary<string, string?> submitted,
            IEnumerable<string> fields)
        {
            var current = CurrentValues(p);
            var changes = new List<ProfileFieldChange>();

            foreach (var field in fields)
            {
                if (!submitted.TryGetValue(field, out var raw) || raw is null) continue;

                var value = raw.Trim();
                var old = current.GetValueOrDefault(field, string.Empty);
                if (!string.Equals(old, value, StringComparison.Ordinal))
                {
                    changes.Add(new ProfileFieldChange(field, ProfileFields.Label(field), old, value));
                }
            }

            return changes;
        }

        /// <summary>Checks the new values, including that a new email and school are usable.</summary>
        public async Task<string?> ValidateAsync(ProfileRecords p, IEnumerable<ProfileFieldChange> changes)
        {
            foreach (var change in changes)
            {
                var value = change.NewValue ?? string.Empty;
                if (ProfileFields.Check(change.Field, value) is { } problem) return problem;

                if (change.Field == ProfileFields.Email)
                {
                    var existing = await _userManager.FindByEmailAsync(value);
                    if (existing is not null && existing.Id != p.User.Id)
                    {
                        return "That email is already registered.";
                    }

                    var key = value.ToLower();
                    var internId = p.Intern?.Id ?? 0;
                    if (await _context.Interns.AnyAsync(i => i.Id != internId && i.Email != null && i.Email.ToLower() == key))
                    {
                        return "That email already belongs to another intern.";
                    }
                }

                if (change.Field == ProfileFields.SchoolName && value.Length > 0)
                {
                    var key = value.ToLower();
                    if (!await _context.Schools.AnyAsync(s => s.Name.ToLower() == key))
                    {
                        return $"The school '{value}' is not in the schools list.";
                    }
                }
            }

            return null;
        }

        /// <summary>Copies the new values onto the account, intern record and signatory. Does not save.</summary>
        public void Apply(ProfileRecords p, IEnumerable<ProfileFieldChange> changes)
        {
            var user = p.User;
            var intern = p.Intern;
            var signatory = p.Signatory;
            var now = AppClock.Now;
            var internChanged = false;
            var signatoryChanged = false;

            foreach (var change in changes)
            {
                var value = (change.NewValue ?? string.Empty).Trim();

                switch (change.Field)
                {
                    case ProfileFields.FirstName:
                        user.FirstName = value;
                        if (intern is not null) { intern.FirstName = value; internChanged = true; }
                        break;
                    case ProfileFields.LastName:
                        user.LastName = value;
                        if (intern is not null) { intern.LastName = value; internChanged = true; }
                        break;
                    case ProfileFields.Email:
                        // Email is also the username in this application.
                        user.Email = value;
                        user.UserName = value;
                        // Interns and signatories are matched to their account by email.
                        if (intern is not null) { intern.Email = value; internChanged = true; }
                        if (signatory is not null) { signatory.Email = value; signatoryChanged = true; }
                        break;
                    case ProfileFields.Office:
                        user.Office = value.Length == 0 ? null : value;
                        // The signatory department decides which interns a supervisor sees.
                        if (signatory is not null && value.Length > 0) { signatory.Department = value; signatoryChanged = true; }
                        break;
                    case ProfileFields.Position:
                        user.Position = value.Length == 0 ? null : value;
                        if (signatory is not null && value.Length > 0) { signatory.Position = value; signatoryChanged = true; }
                        break;
                    default:
                        if (intern is not null && SetInternField(intern, change.Field, value)) internChanged = true;
                        break;
                }
            }

            if (intern is not null && internChanged)
            {
                intern.FullName = BuildInternFullName(intern);
                intern.UpdatedAt = now;
            }

            if (signatory is not null && signatoryChanged) signatory.UpdatedAt = now;
        }

        private static bool SetInternField(Intern intern, string field, string value)
        {
            switch (field)
            {
                case ProfileFields.MiddleName: intern.MiddleName = value; return true;
                case ProfileFields.Suffix: intern.Suffix = value; return true;
                case ProfileFields.ContactNumber: intern.ContactNumber = value; return true;
                case ProfileFields.HouseAddress: intern.HouseAddress = value; return true;
                case ProfileFields.SchoolName: intern.SchoolName = value; intern.School = value; return true;
                case ProfileFields.EducationLevel: intern.EducationLevel = value; return true;
                case ProfileFields.Program: intern.Program = value; return true;
                case ProfileFields.CoordName: intern.CoordName = value; return true;
                case ProfileFields.GuardianName: intern.GuardianName = value; return true;
                case ProfileFields.GuardianContact: intern.GuardianContact = value; return true;
                default: return false;
            }
        }

        /// <summary>"Last, First Middle Suffix", the same form hiring uses.</summary>
        public static string BuildInternFullName(Intern i)
        {
            var name = string.IsNullOrWhiteSpace(i.MiddleName)
                ? $"{i.LastName}, {i.FirstName}"
                : $"{i.LastName}, {i.FirstName} {i.MiddleName}";

            return string.IsNullOrWhiteSpace(i.Suffix) ? name : $"{name} {i.Suffix}";
        }

        public Task<ProfileChangeRequest?> PendingRequestAsync(string userId) =>
            _context.ProfileChangeRequests
                .Where(r => r.UserId == userId && r.Status == ProfileChangeStatus.Pending)
                .OrderByDescending(r => r.RequestedAt)
                .FirstOrDefaultAsync();

        /// <summary>Adds a bell notification for each HR Admin. Does not save.</summary>
        public async Task NotifyHrAdminsAsync(string title, string message, string? link)
        {
            var admins = await _userManager.GetUsersInRoleAsync(UserRoles.HRAdmin);
            foreach (var admin in admins) Notify(admin.Id, title, message, link);
        }

        /// <summary>Adds a bell notification in the Account module. Does not save.</summary>
        public void Notify(string userId, string title, string message, string? link = null)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = userId,
                Title = Truncate(title, 200),
                Message = Truncate(message, 500),
                Module = "Account",
                Link = link,
                IsRead = false,
                CreatedAt = AppClock.Now
            });
        }

        private static string Truncate(string value, int max) =>
            value.Length <= max ? value : value[..(max - 1)] + "…";
    }
}
