using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using OJTMISApi.Models;
using System.Text.Json;

namespace OJTMISApi.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<School> Schools { get; set; } = null!;
        public DbSet<Intern> Interns { get; set; } = null!;
        public DbSet<OJTProgram> Programs { get; set; } = null!;
        public DbSet<Signatory> Signatories { get; set; } = null!;
        public DbSet<InternRequest> InternRequests { get; set; } = null!;
        public DbSet<Applicant> Applicants { get; set; } = null!;
        public DbSet<Notification> Notifications { get; set; } = null!;
        public DbSet<ActivityLog> ActivityLogs { get; set; } = null!;
        public DbSet<DailyTimeRecord> DailyTimeRecords { get; set; } = null!;
        public DbSet<DocumentRequest> DocumentRequests { get; set; } = null!;
        public DbSet<AttendanceAdjustmentRequest> AttendanceAdjustmentRequests { get; set; } = null!;
        public DbSet<GeneratedDocument> GeneratedDocuments { get; set; } = null!;
        public DbSet<ProfileChangeRequest> ProfileChangeRequests { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<School>(entity =>
            {
                entity.HasKey(s => s.Id);

                entity.Property(s => s.Name)
                      .IsRequired()
                      .HasMaxLength(200);

                entity.Property(s => s.Address)
                      .IsRequired()
                      .HasMaxLength(500);

                entity.Property(s => s.CollegeCourses)
                      .HasConversion(
                          values => JsonSerializer.Serialize(values, (JsonSerializerOptions?)null),
                          value => JsonSerializer.Deserialize<List<string>>(value, (JsonSerializerOptions?)null) ?? new List<string>())
                      .Metadata.SetValueComparer(new ValueComparer<List<string>>(
                          (left, right) => left!.SequenceEqual(right!),
                          value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
                          value => value.ToList()));

                entity.Property(s => s.SeniorHighSchoolStrands)
                      .HasConversion(
                          values => JsonSerializer.Serialize(values, (JsonSerializerOptions?)null),
                          value => JsonSerializer.Deserialize<List<string>>(value, (JsonSerializerOptions?)null) ?? new List<string>())
                      .Metadata.SetValueComparer(new ValueComparer<List<string>>(
                          (left, right) => left!.SequenceEqual(right!),
                          value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
                          value => value.ToList()));

                // Timestamps are assigned by the model/controller (AppClock.Now), not by the
                // database, so no provider-specific default value SQL is used. This keeps the
                // context portable across SQL Server and SQLite.
                entity.Property(s => s.CreatedAt)
                      .ValueGeneratedNever();

                entity.Property(s => s.UpdatedAt)
                      .ValueGeneratedNever();

                entity.HasIndex(s => s.Name)
                      .IsUnique()
                      .HasDatabaseName("IX_Schools_Name");
            });

            modelBuilder.Entity<InternRequest>(entity =>
            {
                entity.HasKey(r => r.Id);

                entity.Property(r => r.OfficeCode).IsRequired().HasMaxLength(50);
                entity.Property(r => r.OfficeName).IsRequired().HasMaxLength(200);
                entity.Property(r => r.Skills).HasMaxLength(500);
                entity.Property(r => r.Description).HasMaxLength(1000);
                entity.Property(r => r.Status).IsRequired().HasMaxLength(20).HasDefaultValue("Open");

                entity.Property(r => r.CreatedAt).ValueGeneratedNever();
                entity.Property(r => r.UpdatedAt).ValueGeneratedNever();
            });

            modelBuilder.Entity<Intern>(entity =>
            {
                entity.Property(i => i.Status).IsRequired().HasMaxLength(20).HasDefaultValue("Applicant");

                // A "Hired" intern with a request must point to a real RequestId.
                entity.HasOne<InternRequest>()
                      .WithMany()
                      .HasForeignKey(i => i.RequestId)
                      .OnDelete(DeleteBehavior.Restrict);

                // Every printed ID carries a code no other intern can have.
                entity.HasIndex(i => i.AttendanceQrToken)
                      .IsUnique()
                      .HasFilter("[AttendanceQrToken] IS NOT NULL");
            });

            modelBuilder.Entity<Applicant>(entity =>
            {
                entity.HasKey(a => a.Id);

                entity.Property(a => a.ApplicantNo).IsRequired().HasMaxLength(20);
                entity.Property(a => a.FirstName).IsRequired().HasMaxLength(100);
                entity.Property(a => a.MiddleName).HasMaxLength(100);
                entity.Property(a => a.LastName).IsRequired().HasMaxLength(100);
                entity.Property(a => a.Suffix).HasMaxLength(10);
                entity.Property(a => a.Email).HasMaxLength(200);
                entity.Property(a => a.ContactNumber).HasMaxLength(50);
                entity.Property(a => a.HouseAddress).HasMaxLength(300);
                entity.Property(a => a.SchoolName).HasMaxLength(200);
                entity.Property(a => a.EducationLevel).HasMaxLength(100);
                entity.Property(a => a.Program).HasMaxLength(200);
                entity.Property(a => a.CoordName).HasMaxLength(200);
                entity.Property(a => a.GuardianName).HasMaxLength(200);
                entity.Property(a => a.GuardianContact).HasMaxLength(50);
                entity.Property(a => a.RequirementsCsv).HasMaxLength(50).HasDefaultValue("0,0,0,0,0,0");
                entity.Property(a => a.ApplicantOffice).HasMaxLength(200);
                entity.Property(a => a.Remarks).HasMaxLength(500);
                entity.Property(a => a.RequestNoLabel).HasMaxLength(200);
                entity.Property(a => a.OrientationTime).HasMaxLength(20);
                entity.Property(a => a.OrientationOffice).HasMaxLength(200);

                entity.HasIndex(a => a.ApplicantNo).IsUnique().HasDatabaseName("IX_Applicants_ApplicantNo");

                entity.Property(a => a.CreatedAt).ValueGeneratedNever();
                entity.Property(a => a.UpdatedAt).ValueGeneratedNever();
            });

            modelBuilder.Entity<ApplicationUser>(entity =>
            {
                // Holds the profile picture's URL (/api/avatars/...); the image
                // itself is a file (see AvatarStore). Older rows held the whole
                // image as a data URL until the startup move converts them, so
                // the column stays unbounded: shrinking it in a migration would
                // run before that move and truncate those rows.
                entity.Property(u => u.AvatarUrl)
                      .HasColumnType("nvarchar(max)");
            });

            modelBuilder.Entity<ActivityLog>(entity =>
            {
                entity.HasKey(l => l.Id);
                entity.Property(l => l.UserName).IsRequired().HasMaxLength(200);
                entity.Property(l => l.Category).IsRequired().HasMaxLength(20);
                entity.Property(l => l.Method).IsRequired().HasMaxLength(10);
                entity.Property(l => l.Path).IsRequired().HasMaxLength(300);
                entity.Property(l => l.Action).IsRequired().HasMaxLength(200);
                entity.Property(l => l.Details).HasMaxLength(ActivityLog.DetailsMaxLength);
                entity.Property(l => l.CreatedAt).ValueGeneratedNever();

                entity.HasIndex(l => new { l.Category, l.CreatedAt });
            });

            modelBuilder.Entity<ProfileChangeRequest>(entity =>
            {
                entity.HasKey(r => r.Id);
                entity.Property(r => r.RequestedAt).ValueGeneratedNever();

                // Removing an account removes its change requests too.
                entity.HasOne(r => r.User)
                      .WithMany()
                      .HasForeignKey(r => r.UserId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(r => new { r.Status, r.RequestedAt });
                entity.HasIndex(r => new { r.UserId, r.Status });
            });

            modelBuilder.Entity<Notification>(entity =>
            {
                entity.HasKey(n => n.Id);

                entity.Property(n => n.UserId).IsRequired().HasMaxLength(450);
                entity.Property(n => n.Title).IsRequired().HasMaxLength(200);
                entity.Property(n => n.Message).IsRequired().HasMaxLength(500);
                entity.Property(n => n.Module).IsRequired().HasMaxLength(50);
                entity.Property(n => n.Link).HasMaxLength(300);
                entity.Property(n => n.Type).HasMaxLength(50);
                entity.Property(n => n.CreatedAt).ValueGeneratedNever();

                entity.HasIndex(n => new { n.UserId, n.CreatedAt });
                entity.HasIndex(n => new { n.InternId, n.Type });

                entity.HasOne<ApplicationUser>()
                      .WithMany()
                      .HasForeignKey(n => n.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<Signatory>(entity =>
            {
                entity.HasKey(s => s.Id);

                entity.Property(s => s.Name).IsRequired().HasMaxLength(200);
                entity.Property(s => s.Position).IsRequired().HasMaxLength(150);
                entity.Property(s => s.Department).IsRequired().HasMaxLength(200);
                entity.Property(s => s.Email).IsRequired().HasMaxLength(200);
                entity.Property(s => s.UserId).HasMaxLength(450);

                entity.Property(s => s.ApprovalScope)
                      .IsRequired()
                      .HasMaxLength(20)
                      .HasDefaultValue(SignatoryApprovalScope.Both);

                entity.Property(s => s.CreatedAt).ValueGeneratedNever();
                entity.Property(s => s.UpdatedAt).ValueGeneratedNever();

                // One login account maps to at most one signatory record. The
                // filter keeps unprovisioned directory entries (UserId = null)
                // from conflicting with each other.
                entity.HasIndex(s => s.UserId)
                      .IsUnique()
                      .HasFilter("[UserId] IS NOT NULL")
                      .HasDatabaseName("IX_Signatories_UserId");

                entity.HasIndex(s => new { s.Department, s.ApprovalScope })
                      .HasDatabaseName("IX_Signatories_Department_ApprovalScope");

                // Deleting a login account must not destroy the signatory
                // history; the directory entry simply becomes unlinked.
                entity.HasOne(s => s.User)
                      .WithMany()
                      .HasForeignKey(s => s.UserId)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<GeneratedDocument>(entity =>
            {
                entity.HasKey(d => d.Id);

                entity.Property(d => d.InternName).IsRequired().HasMaxLength(200);
                entity.Property(d => d.DocumentType).IsRequired().HasMaxLength(80);
                entity.Property(d => d.Office).HasMaxLength(200);
                entity.Property(d => d.School).HasMaxLength(200);
                entity.Property(d => d.IdNumber).HasMaxLength(50);
                entity.Property(d => d.SchoolAddress).HasMaxLength(300);
                entity.Property(d => d.EmergencyContactName).HasMaxLength(200);
                entity.Property(d => d.EmergencyContactNumber).HasMaxLength(50);
                entity.Property(d => d.EmergencyContactAddress).HasMaxLength(300);
                entity.Property(d => d.Honorific).HasMaxLength(20);
                entity.Property(d => d.RecipientEmail).HasMaxLength(200);
                entity.Property(d => d.SignatoryName).HasMaxLength(200);
                entity.Property(d => d.SignatoryPosition).HasMaxLength(150);
                entity.Property(d => d.SignatoryOffice).HasMaxLength(200);
                entity.Property(d => d.GeneratedBy).HasMaxLength(200);

                // Issued when the document was generated, not by the database.
                entity.Property(d => d.CreatedAt).ValueGeneratedNever();

                entity.HasIndex(d => new { d.InternId, d.CreatedAt });

                // An issued document is a permanent record: an intern with
                // generated documents cannot be deleted outright.
                entity.HasOne<Intern>()
                      .WithMany()
                      .HasForeignKey(d => d.InternId)
                      .OnDelete(DeleteBehavior.Restrict);

                // The approving officer can be removed without losing the
                // snapshot of who signed the issued certificate.
                entity.HasOne(d => d.Signatory)
                      .WithMany()
                      .HasForeignKey(d => d.SignatoryId)
                      .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<AttendanceAdjustmentRequest>(entity =>
            {
                entity.HasKey(r => r.Id);

                entity.Property(r => r.TargetField)
                      .IsRequired()
                      .HasMaxLength(20)
                      .HasDefaultValue(AttendanceAdjustmentField.MorningOut);

                entity.Property(r => r.Reason).IsRequired().HasMaxLength(500);
                entity.Property(r => r.Status).IsRequired().HasMaxLength(20).HasDefaultValue(AttendanceAdjustmentStatus.Pending);
                entity.Property(r => r.ReviewedBy).HasMaxLength(450);
                entity.Property(r => r.RequestedAt).ValueGeneratedNever();

                entity.HasIndex(r => new { r.InternId, r.RequestedAt });
                entity.HasIndex(r => new { r.Status, r.RequestedAt });

                // The attendance table in this project is DailyTimeRecords, so
                // AttendanceLogId points there while keeping the requested name.
                entity.HasOne(r => r.AttendanceLog)
                      .WithMany()
                      .HasForeignKey(r => r.AttendanceLogId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(r => r.Intern)
                      .WithMany()
                      .HasForeignKey(r => r.InternId)
                      .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(r => r.Reviewer)
                      .WithMany()
                      .HasForeignKey(r => r.ReviewedBy)
                      .OnDelete(DeleteBehavior.SetNull);

                // Maps the approval to the designated DTR officer. If the
                // signatory record is removed the review metadata (ReviewedBy,
                // ReviewedAt, Status) still keeps the approval auditable.
                entity.HasOne(r => r.ApproverSignatory)
                      .WithMany()
                      .HasForeignKey(r => r.ApproverSignatoryId)
                      .OnDelete(DeleteBehavior.SetNull);
            });
        }
    }
}
