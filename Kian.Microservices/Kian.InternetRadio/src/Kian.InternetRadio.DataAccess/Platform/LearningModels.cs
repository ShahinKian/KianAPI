#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LearningCourse
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid CenterId {get;set;}
    public string Title {get;set;}="";
    public string Description {get;set;}="";
    public string Culture {get;set;}="fa";
    public string Status {get;set;}="Draft";
    public DateTimeOffset CreatedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class LearningCourseTranslation
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public string Culture {get;set;}="";
    public string Title {get;set;}="";
    public string Description {get;set;}="";
    public byte[] RowVersion {get;set;}=[];
}
public sealed class LearningModule
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public string Title {get;set;}="";
    public int Position {get;set;}
}
public sealed class LearningLesson
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid ModuleId {get;set;}
    public string Title {get;set;}="";
    public string Kind {get;set;}="";
    public Guid? ContentId {get;set;}
    public int Position {get;set;}
}
public sealed class LearningEnrollment
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset EndsUtc {get;set;}
    public DateTimeOffset? RevokedUtc {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class LearningProgress
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid LessonId {get;set;}
    public long UserId {get;set;}
    public int Percent {get;set;}
    public DateTimeOffset UpdatedUtc {get;set;}
}

public sealed class LearningInstructor
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public long UserId {get;set;}
    public string Role {get;set;}="Instructor";
    public string DisplayName {get;set;}="";
}
public sealed class LearningPrerequisite
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid RequiredCourseId {get;set;}
}
public sealed class LearningModuleTranslation
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid ModuleId {get;set;}
    public string Culture {get;set;}="";
    public string Title {get;set;}="";
    public byte[] RowVersion {get;set;}=[];
}
public sealed class LearningLessonTranslation
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid LessonId {get;set;}
    public string Culture {get;set;}="";
    public string Title {get;set;}="";
    public byte[] RowVersion {get;set;}=[];
}

public sealed class LearningPath
{
    public Guid TenantId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid CenterId {get;set;}
    public string Title {get;set;}="";
    public string Culture {get;set;}="";
    public bool Published {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class LearningPathCourse
{
    public Guid TenantId {get;set;}
    public Guid PathId {get;set;}
    public Guid CourseId {get;set;}
    public int Position {get;set;}
}
public sealed class LearningRelease
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid LessonId {get;set;}
    public int DelayDays {get;set;}
}
public sealed class LearningCompletion
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public long UserId {get;set;}
    public long VerifiedBy {get;set;}
    public DateTimeOffset VerifiedUtc {get;set;}
    public DateTimeOffset? RevokedUtc {get;set;}
    public long? RevokedBy {get;set;}
    public string? RevocationReason {get;set;}
}
