#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class LearningOffer
{
    public Guid TenantId {get;set;}
    public Guid CourseId {get;set;}
    public string Currency {get;set;}="";
    public decimal Amount {get;set;}
    public int AccessDays {get;set;}
    public bool Enabled {get;set;}
    public byte[] RowVersion {get;set;}=[];
}
public sealed class LearningOrder
{
    public Guid TenantId {get;set;}
    public Guid Id {get;set;}
    public Guid CourseId {get;set;}
    public long UserId {get;set;}
    public string Currency {get;set;}="";
    public decimal Amount {get;set;}
    public int AccessDays {get;set;}
    public string Status {get;set;}="Pending";
    public DateTimeOffset CreatedUtc {get;set;}
    public DateTimeOffset ExpiresUtc {get;set;}
    public DateTimeOffset? FulfilledUtc {get;set;}
    public long? ConfirmedBy {get;set;}
    public string? PaymentReference {get;set;}
}
