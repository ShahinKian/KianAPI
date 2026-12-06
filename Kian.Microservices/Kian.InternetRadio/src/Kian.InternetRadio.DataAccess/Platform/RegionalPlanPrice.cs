#nullable enable
namespace Kian.InternetRadio.DataAccess.Platform;
public sealed class RegionalPlanPrice
{
    public Guid Id {get;set;}=Guid.NewGuid();
    public Guid PlanId {get;set;}
    public string Country {get;set;}="";
    public string Currency {get;set;}="";
    public decimal MonthlyPrice {get;set;}
    public DateTimeOffset StartsUtc {get;set;}
    public DateTimeOffset? EndsUtc {get;set;}
}
