using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LearningDbContext(DbContextOptions<LearningDbContext> options):DbContext(options)
{
    public DbSet<LearningCourse> Courses=>Set<LearningCourse>();
    public DbSet<LearningCourseTranslation> Translations=>Set<LearningCourseTranslation>();
    public DbSet<LearningModule> Modules=>Set<LearningModule>();
    public DbSet<LearningLesson> Lessons=>Set<LearningLesson>();
    public DbSet<LearningEnrollment> Enrollments=>Set<LearningEnrollment>();
    public DbSet<LearningProgress> Progress=>Set<LearningProgress>();
    public DbSet<LearningInstructor> Instructors=>Set<LearningInstructor>();
    public DbSet<LearningPrerequisite> Prerequisites=>Set<LearningPrerequisite>();
    public DbSet<LearningModuleTranslation> ModuleTranslations=>Set<LearningModuleTranslation>();
    public DbSet<LearningLessonTranslation> LessonTranslations=>Set<LearningLessonTranslation>();
    public DbSet<LearningPath> Paths=>Set<LearningPath>();
    public DbSet<LearningPathCourse> PathCourses=>Set<LearningPathCourse>();
    public DbSet<LearningRelease> Releases=>Set<LearningRelease>();
    public DbSet<LearningCompletion> Completions=>Set<LearningCompletion>();
    public DbSet<LearningOffer> Offers=>Set<LearningOffer>();
    public DbSet<LearningOrder> Orders=>Set<LearningOrder>();
    public DbSet<LearningCertificate> Certificates=>Set<LearningCertificate>();
    public DbSet<ClassroomSession> ClassroomSessions=>Set<ClassroomSession>();
    public DbSet<ClassroomSeat> ClassroomSeats=>Set<ClassroomSeat>();
    public DbSet<ClassroomAttendance> ClassroomAttendance=>Set<ClassroomAttendance>();
    public DbSet<ClassroomLiveLink> ClassroomLiveLinks=>Set<ClassroomLiveLink>();
    public DbSet<ClassroomInteractivePolicy> ClassroomInteractivePolicies=>Set<ClassroomInteractivePolicy>();
    public DbSet<ClassroomParticipation> ClassroomParticipations=>Set<ClassroomParticipation>();
    public DbSet<ClassroomPresenceEvent> ClassroomPresenceEvents=>Set<ClassroomPresenceEvent>();
    public DbSet<ClassroomRecording> ClassroomRecordings=>Set<ClassroomRecording>();
    public DbSet<ClassroomCapture> ClassroomCaptures=>Set<ClassroomCapture>();
    public DbSet<LearningAssessment> Assessments=>Set<LearningAssessment>();
    public DbSet<LearningQuestion> Questions=>Set<LearningQuestion>();
    public DbSet<LearningAssessmentAttempt> AssessmentAttempts=>Set<LearningAssessmentAttempt>();
    public DbSet<LearningAssessmentStart> AssessmentStarts=>Set<LearningAssessmentStart>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LearningAssessmentStart>(e=>{
            e.ToTable("LearningAssessmentStart");e.HasKey(x=>new{x.TenantId,x.CourseId,x.AssessmentId,x.UserId});
            e.HasOne<LearningAssessment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.AssessmentId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningEnrollment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningAssessment>(e=>{
            e.ToTable("LearningAssessment");e.HasKey(x=>new{x.TenantId,x.CourseId,x.Id});
            e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.Status).HasMaxLength(20);e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningQuestion>(e=>{
            e.ToTable("LearningQuestion");e.HasKey(x=>new{x.TenantId,x.CourseId,x.AssessmentId,x.Id});
            e.Property(x=>x.Prompt).HasMaxLength(2000);e.Property(x=>x.OptionsJson).HasMaxLength(4000);
            e.HasOne<LearningAssessment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.AssessmentId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningAssessmentAttempt>(e=>{
            e.ToTable("LearningAssessmentAttempt");e.HasKey(x=>new{x.TenantId,x.CourseId,x.AssessmentId,x.UserId});
            e.Property(x=>x.AnswersJson).HasMaxLength(4000);
            e.HasOne<LearningAssessment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.AssessmentId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningEnrollment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomCapture>(e=>{
            e.ToTable("ClassroomCapture");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId});
            e.HasIndex(x=>x.Id).IsUnique();e.Property(x=>x.State).HasMaxLength(20);e.Property(x=>x.ProviderId).HasMaxLength(100);
            e.HasOne<ClassroomSession>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.SessionId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomRecording>(e=>{
            e.ToTable("ClassroomRecording");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.Id});
            e.HasIndex(x=>new{x.TenantId,x.ContentId}).IsUnique();
            e.Property(x=>x.WithdrawalReason).HasMaxLength(500);
            e.HasIndex(x=>new{x.TenantId,x.AssetId}).IsUnique().HasFilter("[AssetId] IS NOT NULL");
            e.Property(x=>x.Status).HasMaxLength(20);e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ClassroomSession>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.SessionId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomPresenceEvent>(e=>{
            e.ToTable("ClassroomPresenceEvent");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.EventId});
            e.Property(x=>x.EventId).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
            e.Property(x=>x.ParticipantSid).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
            e.Property(x=>x.Kind).HasMaxLength(20);
            e.HasIndex(x=>new{x.TenantId,x.CourseId,x.SessionId,x.UserId,x.OccurredUtc});
            e.HasOne<ClassroomParticipation>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomInteractivePolicy>(e=>{
            e.ToTable("ClassroomInteractivePolicy");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId});
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ClassroomSession>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.SessionId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomParticipation>(e=>{
            e.ToTable("ClassroomParticipation");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.UserId});
            e.HasOne<ClassroomSession>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.SessionId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomLiveLink>(e=>{
            e.ToTable("ClassroomLiveLink");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId});
            e.HasIndex(x=>new{x.TenantId,x.ChannelId}).IsUnique();
            e.HasOne<ClassroomSession>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.SessionId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomSession>(e=>{
            e.ToTable("ClassroomSession");e.HasKey(x=>new{x.TenantId,x.CourseId,x.Id});
            e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.Culture).HasMaxLength(32);
            e.Property(x=>x.Mode).HasMaxLength(20);e.Property(x=>x.Venue).HasMaxLength(500);
            e.Property(x=>x.Status).HasMaxLength(20);e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomSeat>(e=>{
            e.ToTable("ClassroomSeat");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.UserId});
            e.HasOne<ClassroomSession>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.SessionId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningEnrollment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ClassroomAttendance>(e=>{
            e.ToTable("ClassroomAttendance");e.HasKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.UserId});
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<ClassroomSeat>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.SessionId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningCertificate>(e=>{
            e.ToTable("LearningCertificate");e.HasKey(x=>new{x.TenantId,x.Id});
            e.HasIndex(x=>new{x.TenantId,x.CourseId,x.UserId}).IsUnique();
            e.Property(x=>x.CourseTitle).HasMaxLength(300);e.Property(x=>x.Culture).HasMaxLength(32);
            e.Property(x=>x.RevocationReason).HasMaxLength(500);
            e.HasOne<LearningCompletion>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningOffer>(e=>{
            e.ToTable("LearningOffer");e.HasKey(x=>new{x.TenantId,x.CourseId,x.Currency});
            e.Property(x=>x.Currency).HasMaxLength(3);e.Property(x=>x.Amount).HasPrecision(19,4);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningOrder>(e=>{
            e.ToTable("LearningOrder");e.HasKey(x=>new{x.TenantId,x.Id});
            e.Property(x=>x.Currency).HasMaxLength(3);e.Property(x=>x.Amount).HasPrecision(19,4);
            e.Property(x=>x.Status).HasMaxLength(20);e.Property(x=>x.PaymentReference).HasMaxLength(150);
            e.HasIndex(x=>x.PaymentReference).IsUnique().HasFilter("[PaymentReference] IS NOT NULL");
            e.HasIndex(x=>new{x.TenantId,x.UserId,x.CreatedUtc});
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningPath>(e=>{
            e.ToTable("LearningPath");e.HasKey(x=>new{x.TenantId,x.Id});e.Property(x=>x.Title).HasMaxLength(300);
            e.Property(x=>x.Culture).HasMaxLength(32);e.Property(x=>x.RowVersion).IsRowVersion();
        });
        modelBuilder.Entity<LearningPathCourse>(e=>{
            e.ToTable("LearningPathCourse");e.HasKey(x=>new{x.TenantId,x.PathId,x.CourseId});
            e.HasIndex(x=>new{x.TenantId,x.PathId,x.Position}).IsUnique();
            e.HasOne<LearningPath>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.PathId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningRelease>(e=>{
            e.ToTable("LearningRelease");e.HasKey(x=>new{x.TenantId,x.CourseId,x.LessonId});
            e.HasOne<LearningLesson>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.LessonId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningCompletion>(e=>{
            e.ToTable("LearningCompletion");e.HasKey(x=>new{x.TenantId,x.CourseId,x.UserId});
            e.Property(x=>x.RevocationReason).HasMaxLength(500);
            e.HasOne<LearningEnrollment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningInstructor>(e=>{
            e.ToTable("LearningInstructor");e.HasKey(x=>new{x.TenantId,x.CourseId,x.UserId});
            e.Property(x=>x.Role).HasMaxLength(20);e.Property(x=>x.DisplayName).HasMaxLength(200);
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningPrerequisite>(e=>{
            e.ToTable("LearningPrerequisite");e.HasKey(x=>new{x.TenantId,x.CourseId,x.RequiredCourseId});
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.RequiredCourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningModuleTranslation>(e=>{
            e.ToTable("LearningModuleTranslation");e.HasKey(x=>new{x.TenantId,x.CourseId,x.ModuleId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(32);e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningModule>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.ModuleId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningLessonTranslation>(e=>{
            e.ToTable("LearningLessonTranslation");e.HasKey(x=>new{x.TenantId,x.CourseId,x.LessonId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(32);e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningLesson>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.LessonId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningCourse>(e=>{
            e.ToTable("LearningCourse");e.HasKey(x=>new{x.TenantId,x.Id});
            e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.Description).HasMaxLength(4000);
            e.Property(x=>x.Culture).HasMaxLength(32);e.Property(x=>x.Status).HasMaxLength(20);e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasIndex(x=>new{x.TenantId,x.CenterId,x.Status});
        });
        modelBuilder.Entity<LearningCourseTranslation>(e=>{
            e.ToTable("LearningCourseTranslation");e.HasKey(x=>new{x.TenantId,x.CourseId,x.Culture});
            e.Property(x=>x.Culture).HasMaxLength(32);e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.Description).HasMaxLength(4000);
            e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningModule>(e=>{
            e.ToTable("LearningModule");e.HasKey(x=>new{x.TenantId,x.CourseId,x.Id});e.Property(x=>x.Title).HasMaxLength(300);
            e.HasIndex(x=>new{x.TenantId,x.CourseId,x.Position}).IsUnique();
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningLesson>(e=>{
            e.ToTable("LearningLesson");e.HasKey(x=>new{x.TenantId,x.CourseId,x.Id});
            e.Property(x=>x.Title).HasMaxLength(300);e.Property(x=>x.Kind).HasMaxLength(20);
            e.HasIndex(x=>new{x.TenantId,x.CourseId,x.ModuleId,x.Position}).IsUnique();
            e.HasOne<LearningModule>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.ModuleId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningEnrollment>(e=>{
            e.ToTable("LearningEnrollment");e.HasKey(x=>new{x.TenantId,x.CourseId,x.UserId});e.Property(x=>x.RowVersion).IsRowVersion();
            e.HasOne<LearningCourse>().WithMany().HasForeignKey(x=>new{x.TenantId,Id=x.CourseId}).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningProgress>(e=>{
            e.ToTable("LearningProgress");e.HasKey(x=>new{x.TenantId,x.CourseId,x.LessonId,x.UserId});
            e.HasOne<LearningLesson>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,Id=x.LessonId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LearningEnrollment>().WithMany().HasForeignKey(x=>new{x.TenantId,x.CourseId,x.UserId}).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
