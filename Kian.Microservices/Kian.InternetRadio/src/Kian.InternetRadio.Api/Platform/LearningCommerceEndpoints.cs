#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;
namespace Kian.InternetRadio.Api.Platform;
internal static class LearningCommerceEndpoints
{
    internal static void Map(RouteGroupBuilder g)
    {
        g.MapPut("/courses/{course:guid}/offers/{currency}",Offer);
        g.MapGet("/courses/{course:guid}/offers",Offers);
        g.MapPut("/courses/{course:guid}/orders/{order:guid}",Purchase);
        g.MapGet("/orders",Orders);
        g.MapPut("/orders/{order:guid}/confirm",Confirm).RequireAuthorization("PlatformAdmin");
        g.MapDelete("/orders/{order:guid}",Cancel);
    }
    public sealed record OfferInput(decimal Amount,int AccessDays,bool Enabled,byte[]? RowVersion);
    private static async Task<IResult> Offer(Guid tenant,Guid course,string currency,OfferInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,true,ct) is not {Status:"Published"})return Results.NotFound();
        if(input.Amount<0 || input.Amount>100000000000000m || !MoneyPolicy.Valid(currency,input.Amount) || input.AccessDays is <1 or >366)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct))return Results.NotFound();
        var q=db.Offers.Where(x=>x.TenantId==tenant && x.CourseId==course);
        var row=await q.SingleOrDefaultAsync(x=>x.Currency==currency,ct);
        if(row is null)
        {
            if(input.RowVersion is not null || await q.CountAsync(ct)>=32)return Results.Conflict();
            row=new(){TenantId=tenant,CourseId=course,Currency=currency};db.Offers.Add(row);
        }
        else if(!LearningEndpoints.Version(row.RowVersion,input.RowVersion))return Results.Conflict();
        row.Amount=input.Amount;row.AccessDays=input.AccessDays;row.Enabled=input.Enabled;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(new{row.Currency,row.Amount,row.AccessDays,row.Enabled,row.RowVersion});
    }
    private static async Task<IResult> Offers(Guid tenant,Guid course,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(await LearningEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"})return Results.NotFound();
        return Results.Ok(await db.Offers.AsNoTracking().Where(x=>x.TenantId==tenant && x.CourseId==course && x.Enabled)
            .OrderBy(x=>x.Currency).Take(32).Select(x=>new{x.Currency,x.Amount,x.AccessDays,x.RowVersion}).ToListAsync(ct));
    }
    public sealed record PurchaseInput(string Currency,decimal ExpectedAmount,int ExpectedAccessDays);
    private static object View(LearningOrder x)=>new{x.Id,x.CourseId,x.Currency,x.Amount,x.AccessDays,x.Status,x.CreatedUtc,x.ExpiresUtc,x.FulfilledUtc,
        paymentProviderConnected=false};
    private static async Task<bool> Eligible(LearningDbContext db,Guid tenant,Guid course,long actor,CancellationToken ct)=>
        await db.Courses.AnyAsync(x=>x.TenantId==tenant && x.Id==course && x.Status=="Published",ct) &&
        !await db.Prerequisites.AnyAsync(x=>x.TenantId==tenant && x.CourseId==course &&
            !db.Completions.Any(v=>v.TenantId==tenant && v.CourseId==x.RequiredCourseId && v.UserId==actor && v.RevokedUtc==null),ct);
    private static async Task<bool> Fulfill(LearningDbContext db,LearningOrder row,DateTimeOffset now,CancellationToken ct)
    {
        if(!await Eligible(db,row.TenantId,row.CourseId,row.UserId,ct))return false;
        var enrollment=await db.Enrollments.SingleOrDefaultAsync(x=>x.TenantId==row.TenantId && x.CourseId==row.CourseId && x.UserId==row.UserId,ct);
        if(enrollment is not null && (enrollment.RevokedUtc is not null || enrollment.StartsUtc>now))return false;
        // Free offers are one-time grants, not unlimited renewals across currencies.
        if(row.Amount==0 && await db.Orders.AnyAsync(x=>x.TenantId==row.TenantId && x.CourseId==row.CourseId && x.UserId==row.UserId && x.Status=="Fulfilled" && x.Amount==0,ct))return false;
        var endBase=enrollment is not null && enrollment.EndsUtc>now?enrollment.EndsUtc:now;
        if(endBase>now.AddDays(366-row.AccessDays))return false;
        if(enrollment is null){enrollment=new(){TenantId=row.TenantId,CourseId=row.CourseId,UserId=row.UserId,StartsUtc=now};db.Enrollments.Add(enrollment);}
        else if(enrollment.EndsUtc<=now)enrollment.StartsUtc=now;
        enrollment.EndsUtc=endBase.AddDays(row.AccessDays);
        row.Status="Fulfilled";row.FulfilledUtc=now;return true;
    }
    private static async Task<IResult> Purchase(Guid tenant,Guid course,Guid order,PurchaseInput input,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!config.GetValue<bool>("Learning:Commerce:Enabled"))return Results.NotFound();
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || await LearningEndpoints.Allowed(db,access,user,tenant,course,false,ct) is not {Status:"Published"})return Results.NotFound();
        if(order==Guid.Empty || input.ExpectedAmount<0 || !MoneyPolicy.Valid(input.Currency,input.ExpectedAmount) || input.ExpectedAccessDays is <1 or >366)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var existing=await db.Orders.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==order,ct);
        if(existing is not null)return existing.UserId==actor && existing.CourseId==course && string.Equals(existing.Currency, input.Currency, StringComparison.Ordinal) &&
            existing.Amount==input.ExpectedAmount && existing.AccessDays==input.ExpectedAccessDays?Results.Ok(View(existing)):Results.Conflict();
        if(!await Eligible(db,tenant,course,actor,ct))return Results.Conflict("Prerequisite completion required.");
        var offer=await db.Offers.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.CourseId==course && x.Currency==input.Currency && x.Enabled,ct);
        if(offer is null)return Results.NotFound();
        if(offer.Amount!=input.ExpectedAmount || offer.AccessDays!=input.ExpectedAccessDays)return Results.Conflict("Offer changed.");
        var now=DateTimeOffset.UtcNow;
        if(await db.Orders.AnyAsync(x=>x.TenantId==tenant && x.UserId==actor && x.CourseId==course && x.Status=="Pending" && x.ExpiresUtc>now,ct) ||
            await db.Orders.CountAsync(x=>x.TenantId==tenant && x.UserId==actor && x.CreatedUtc>=now.AddDays(-1),ct)>=20)return Results.Conflict();
        var row=new LearningOrder{TenantId=tenant,Id=order,CourseId=course,UserId=actor,Currency=offer.Currency,Amount=offer.Amount,
            AccessDays=offer.AccessDays,CreatedUtc=now,ExpiresUtc=now.AddMinutes(30)};
        if(row.Amount==0 && !await Fulfill(db,row,now,ct))return Results.Conflict("Enrollment unavailable.");
        db.Orders.Add(row);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(View(row));
    }
    public sealed record ConfirmInput(decimal Amount,string Currency,string Reference);
    // Administrative confirmation of independently reconciled payment, not a payment provider callback.
    private static async Task<IResult> Confirm(Guid tenant,Guid order,ConfirmInput input,LearningDbContext db,RadioDbContext radio,TenantAccess access,ClaimsPrincipal user,IConfiguration config,CancellationToken ct)
    {
        if(!config.GetValue<bool>("Learning:Commerce:Enabled") || !config.GetValue<bool>("Learning:Commerce:ManualConfirmationEnabled"))return Results.NotFound();
        var issuer=AudienceEntitlement.Actor(user);
        if(issuer<=0 || !await access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(input.Amount<=0 || !MoneyPolicy.Valid(input.Currency,input.Amount) || string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Length>150)return Results.BadRequest();
        var reference=input.Reference.Trim();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Orders.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==order,ct);
        if(row is null || issuer==row.UserId)return Results.NotFound();
        if(string.Equals(row.Status, "Fulfilled", StringComparison.Ordinal))return row.Amount==input.Amount && string.Equals(row.Currency, input.Currency, StringComparison.Ordinal) && string.Equals(row.PaymentReference, reference, StringComparison.Ordinal)?Results.Ok(View(row)):Results.Conflict();
        if(!string.Equals(row.Status, "Pending", StringComparison.Ordinal) || row.ExpiresUtc<=DateTimeOffset.UtcNow || row.Amount!=input.Amount || !string.Equals(row.Currency, input.Currency, StringComparison.Ordinal))return Results.Conflict();
        if(!await radio.CompanyUsers.AnyAsync(x=>x.UserId==row.UserId && x.Company.PublicId==tenant && x.Company.IsActive && !x.Company.IsDeleted,ct))return Results.NotFound();
        if(await db.Orders.AnyAsync(x=>x.PaymentReference==reference,ct))return Results.Conflict();
        if(!await Fulfill(db,row,DateTimeOffset.UtcNow,ct))return Results.Conflict("Enrollment unavailable; reconcile payment separately.");
        row.PaymentReference=reference;row.ConfirmedBy=issuer;
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(View(row));
    }
    private static async Task<IResult> Orders(Guid tenant,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct,int page=1,int size=25)
    {
        http.Response.Headers.CacheControl="private, no-store";
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        if(page is <1 or >1000 || size is <1 or >100)return Results.BadRequest();
        var rows=await db.Orders.AsNoTracking().Where(x=>x.TenantId==tenant && x.UserId==actor)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Skip((page-1)*size).Take(size).ToListAsync(ct);
        return Results.Ok(rows.Select(View));
    }
    private static async Task<IResult> Cancel(Guid tenant,Guid order,LearningDbContext db,TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        var actor=AudienceEntitlement.Actor(user);
        if(actor<=0 || !await access.Companies(user).AnyAsync(x=>x.PublicId==tenant,ct))return Results.NotFound();
        return await db.Orders.Where(x=>x.TenantId==tenant && x.Id==order && x.UserId==actor && x.Status=="Pending")
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Cancelled"),ct)==1?Results.NoContent():Results.NotFound();
    }
}
