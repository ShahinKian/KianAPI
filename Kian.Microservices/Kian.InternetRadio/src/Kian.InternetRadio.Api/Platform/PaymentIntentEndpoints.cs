#nullable enable
using System.Security.Claims;
using Kian.Core.Globalization;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;
public static class PaymentIntentEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapPut("/invoices/{invoice:guid}/payment-intents/{intent:guid}",Create).RequireAuthorization("PlatformAdmin");
        group.MapGet("/invoices/{invoice:guid}/payment-intents",List);
        group.MapPut("/invoices/{invoice:guid}/payment-intents/{intent:guid}/cancel",Cancel).RequireAuthorization("PlatformAdmin");
        group.MapPost("/invoices/{invoice:guid}/payment-intents/expire",Expire).RequireAuthorization("PlatformAdmin");
    }
    private static Task<bool> Allowed(TenantAccess access,ClaimsPrincipal user,Guid tenant,CancellationToken ct)=>
        access.Companies(user,true).AnyAsync(x=>x.PublicId==tenant,ct);
    public sealed record Request(decimal ExpectedAmount,string ExpectedCurrency);
    // Staging only: no external provider is invoked, no funds are moved.
    private static async Task<IResult> Create(Guid tenant,Guid invoice,Guid intent,Request input,CommercialDbContext db,
        TenantAccess access,ClaimsPrincipal user,IConfiguration config,HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(!config.GetValue<bool>("Commerce:PaymentIntents:Enabled"))return Results.StatusCode(503);
        if(intent==Guid.Empty || input.ExpectedAmount<=0 || !MoneyPolicy.Valid(input.ExpectedCurrency,input.ExpectedAmount) ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Invoices.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==invoice,ct);
        if(row is null)return Results.NotFound();
        var existing=await db.PaymentIntents.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==intent,ct);
        http.Response.Headers.CacheControl="private, no-store";
        if(existing is not null)
            return existing.InvoiceId==invoice && string.Equals(existing.Currency, input.ExpectedCurrency, StringComparison.Ordinal) && existing.Amount==input.ExpectedAmount
                ?Results.Ok(View(existing)):Results.Conflict();
        if(!string.Equals(row.Status, "Issued", StringComparison.Ordinal))return Results.Conflict();
        var paid=await db.Payments.Where(x=>x.TenantId==tenant && x.InvoiceId==invoice).SumAsync(x=>x.Amount,ct);
        var amount=row.Amount-paid;
        if(amount<=0 || amount!=input.ExpectedAmount || !string.Equals(row.Currency, input.ExpectedCurrency, StringComparison.Ordinal))return Results.Conflict("Balance changed.");
        if(await db.PaymentIntents.AnyAsync(x=>x.TenantId==tenant && x.InvoiceId==invoice && x.Status=="Pending",ct))
            return Results.Conflict("Payment intent pending.");
        if(await db.PaymentIntents.CountAsync(x=>x.TenantId==tenant && x.InvoiceId==invoice,ct)>=100)return Results.Conflict("Intent limit reached.");
        var now=DateTimeOffset.UtcNow;
        var order=new PaymentIntent{TenantId=tenant,Id=intent,InvoiceId=invoice,Provider="Unassigned",Currency=row.Currency,
            Amount=amount,CreatedUtc=now,ExpiresUtc=now.AddMinutes(30),ActorId=actor};
        db.PaymentIntents.Add(order);
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.Ok(View(order));
    }
    private static object View(PaymentIntent x)=>new {x.Id,x.InvoiceId,x.Provider,x.Currency,x.Amount,x.Status,x.CreatedUtc,x.ExpiresUtc,x.RowVersion};
    private static async Task<IResult> List(Guid tenant,Guid invoice,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,
        HttpContext http,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(!await db.Invoices.AnyAsync(x=>x.TenantId==tenant && x.Id==invoice,ct))return Results.NotFound();
        var rows=await db.PaymentIntents.AsNoTracking().Where(x=>x.TenantId==tenant && x.InvoiceId==invoice)
            .OrderByDescending(x=>x.CreatedUtc).ThenBy(x=>x.Id).Take(100).ToListAsync(ct);
        http.Response.Headers.CacheControl="private, no-store";
        return Results.Ok(rows.Select(View));
    }
    // Only unassigned staging intents can be expired locally. Never assume external funds were not collected.
    private static async Task<IResult> Expire(Guid tenant,Guid invoice,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0)return Results.BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(!await db.Invoices.AnyAsync(x=>x.TenantId==tenant&&x.Id==invoice,ct))return Results.NotFound();
        var now=DateTimeOffset.UtcNow;
        var count=await db.PaymentIntents.Where(x=>x.TenantId==tenant&&x.InvoiceId==invoice&&x.Status=="Pending"&&x.Provider=="Unassigned"&&x.ExpiresUtc<=now)
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Cancelled").SetProperty(x=>x.CancelledUtc,(DateTimeOffset?)now).SetProperty(x=>x.CancelledBy,(long?)actor),ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new{cancelledExpiredIntents=count,providerSettlementVerified=false});
    }
    public sealed record CancelRequest(byte[] RowVersion);
    private static async Task<IResult> Cancel(Guid tenant,Guid invoice,Guid intent,CancelRequest input,CommercialDbContext db,
        TenantAccess access,ClaimsPrincipal user,CancellationToken ct)
    {
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        if(input.RowVersion is not {Length:8} || !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor)||actor<=0)
            return Results.BadRequest();
        var row=await db.PaymentIntents.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.InvoiceId==invoice && x.Id==intent,ct);
        if(row is null)return Results.NotFound();
        if(!string.Equals(row.Status, "Pending", StringComparison.Ordinal) || !string.Equals(row.Provider, "Unassigned", StringComparison.Ordinal) || !row.RowVersion.SequenceEqual(input.RowVersion))return Results.Conflict();
        row.Status="Cancelled";row.CancelledUtc=DateTimeOffset.UtcNow;row.CancelledBy=actor;
        try{await db.SaveChangesAsync(ct);}catch(DbUpdateConcurrencyException){return Results.Conflict();}
        return Results.Ok(View(row));
    }
}
