#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LearningAssessment
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public string Title {get;set;}="";
    public string Status {get;set;}="Draft";
    public int PassPercent {get;set;}
    public int DurationMinutes {get;set;}
    public byte[] RowVersion {get;set;}=Array.Empty<byte>();
}
public sealed class LearningQuestion
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid AssessmentId {get;set;}
    public Guid Id {get;set;}=Guid.NewGuid();
    public string Prompt {get;set;}="";
    public string OptionsJson {get;set;}="";
    public int CorrectIndex {get;set;}
}
public sealed class LearningAssessmentAttempt
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid AssessmentId {get;set;}
    public long UserId {get;set;}
    public string AnswersJson {get;set;}="";
    public int ScorePercent {get;set;}
    public DateTimeOffset SubmittedUtc {get;set;}
}
public sealed class LearningAssessmentStart
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public Guid AssessmentId {get;set;}
    public long UserId {get;set;}
    public DateTimeOffset StartedUtc {get;set;}
    public DateTimeOffset DeadlineUtc {get;set;}
}
