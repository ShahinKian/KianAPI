#nullable enable
using Kian.Core.Globalization;
using System.Security.Claims;
using Kian.InternetRadio.Api.Tenancy;
using Kian.InternetRadio.DataAccess.Platform;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Platform;

public static class CommercialEndpoints
{
    public static void Map(WebApplication app)
    {
        var g = app.MapGroup("/api/v1/tenants/{tenant:guid}/commercial").RequireAuthorization().RequireRateLimiting("tenant-api");
        RegionalPriceEndpoints.Map(g);
        FinancialReferenceEndpoints.Map(g);
        ChargeEndpoints.Map(g);
        CouponEndpoints.Map(g);
        MarketEndpoints.Map(g);
        PaymentIntentEndpoints.Map(g);
        g.MapPost("/plans", CreatePlan).RequireAuthorization("PlatformAdmin");
        g.MapGet("/plans", ListPlans);
        g.MapPost("/subscriptions", Subscribe).RequireAuthorization("PlatformAdmin");
        g.MapGet("/subscriptions", Subscriptions);
        g.MapGet("/invoices", Invoices);
        g.MapGet("/invoices/{invoice:guid}/summary", InvoiceSummary);
        g.MapPost("/invoices/{invoice:guid}/payments", Pay).RequireAuthorization("PlatformAdmin");
    }
    private static Task<bool> Allowed(TenantAccess access, ClaimsPrincipal user, Guid tenant, CancellationToken ct) =>
        access.Companies(user, true).AnyAsync(x => x.PublicId == tenant, ct);

    private static async Task<IResult> CreatePlan(Guid tenant, ServicePlan input, CommercialDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 ||
            !MoneyPolicy.Valid(input.Currency,input.MonthlyPrice) || input.MonthlyPrice > 100000000000000m ||
            input.StorageLimitBytes <= 0 || input.CenterLimit is < 1 or > 10000 || input.ConcurrentSessions is < 1 or > 1000)
            return Results.BadRequest();
        input.Id = Guid.NewGuid(); input.Active = true; db.Plans.Add(input); await db.SaveChangesAsync(ct);
        return Results.Ok(new { input.Id });
    }

    private static async Task<IResult> ListPlans(Guid tenant, CommercialDbContext db, TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        return Results.Ok(await db.Plans.AsNoTracking().Where(x => x.Active && (!db.Markets.Any(m=>m.TenantId==tenant) || db.Markets.Any(m=>m.TenantId==tenant && m.Enabled && m.AllowBasePrice && m.Currency==x.Currency))).OrderBy(x => x.MonthlyPrice).Take(100).ToListAsync(ct));
    }

    public sealed record SubscriptionRequest(Guid PlanId, DateTimeOffset StartsUtc, int Months, Guid? PriceId=null, decimal? ExpectedAmount=null, string? ExpectedCurrency=null, Guid? ChargeRuleId=null, decimal? ExpectedFinalAmount=null,string? CouponCode=null);
    private static async Task<IResult> Subscribe(Guid tenant, SubscriptionRequest input, CommercialDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        if (input.Months is < 1 or > 36 || input.StartsUtc < DateTimeOffset.UtcNow.AddDays(-1) ||
            input.StartsUtc > DateTimeOffset.UtcNow.AddYears(1)) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var plan = await db.Plans.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.PlanId && x.Active, ct);
        if (plan is null) return Results.NotFound();
        var start = input.StartsUtc.ToUniversalTime(); var end = start.AddMonths(input.Months);
        if(!long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture,out var actor) || actor<=0) return Results.BadRequest();
        var (country,currency,monthly,priceError)=await ResolvePriceAsync(db,tenant,input,plan.Currency,plan.MonthlyPrice,ct);
        if(priceError is not null)return priceError;
        var amount=monthly*input.Months;
        if(!MoneyPolicy.Valid(currency,amount)) return Results.BadRequest();
        var subtotal=amount;
        var (rule,breakdown,coupon,chargeError)=await ResolveChargeAsync(db,tenant,input,plan.Id,currency,country,subtotal,ct);
        if(chargeError is not null)return chargeError;
        amount=breakdown.Total;
        if (await db.Subscriptions.AnyAsync(x => x.TenantId == tenant && x.Status == "Active" && x.StartsUtc < end && x.EndsUtc > start, ct))
            return Results.Conflict("Overlapping subscription.");
        var subscription = new TenantSubscription { TenantId = tenant, PlanId = plan.Id, StartsUtc = start,
            EndsUtc = end, AgreedPrice = amount, Currency = currency };
        var invoice = new TenantInvoice { TenantId = tenant, SubscriptionId = subscription.Id, Amount = amount,
            Currency = currency, IssuedUtc = DateTimeOffset.UtcNow, DueUtc = start, Status = amount == 0 ? "Paid" : "Issued" };
        db.Subscriptions.Add(subscription); db.Invoices.Add(invoice);
        db.PriceSnapshots.Add(new InvoicePriceSnapshot{TenantId=tenant,InvoiceId=invoice.Id,PlanId=plan.Id,
            RegionalPriceId=input.PriceId,Country=country,Currency=currency,MonthlyPrice=monthly,Months=input.Months,
            Total=subtotal,RecordedUtc=invoice.IssuedUtc,ActorId=actor});
        db.InvoiceCharges.Add(new InvoiceCharge{TenantId=tenant,InvoiceId=invoice.Id,RuleId=rule?.Id,Currency=currency,
            Subtotal=subtotal,Discount=breakdown.Discount,Tax=breakdown.Tax,Total=amount,
            TaxPercent=rule?.TaxPercent??0,DiscountKind=rule?.DiscountKind??"None",DiscountValue=rule?.DiscountValue??0});
        if(coupon is not null)
        {
            coupon.UsedCount++;
            db.CouponRedemptions.Add(new CouponRedemption{TenantId=tenant,CouponId=coupon.Id,InvoiceId=invoice.Id,
                ActorId=actor,RecordedUtc=invoice.IssuedUtc});
        }
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch(DbUpdateException) { return Results.Conflict(); }
        return Results.Ok(new { subscription.Id, invoiceId = invoice.Id, amount, Currency=currency });
    }

    private static async Task<IResult> Subscriptions(Guid tenant, CommercialDbContext db, TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        return Results.Ok(await db.Subscriptions.AsNoTracking().Where(x => x.TenantId == tenant).OrderByDescending(x => x.StartsUtc).Take(100).ToListAsync(ct));
    }

    private static async Task<IResult> Invoices(Guid tenant, CommercialDbContext db, TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        return Results.Ok(await db.Invoices.AsNoTracking().Where(x => x.TenantId == tenant).OrderByDescending(x => x.IssuedUtc).Take(100).ToListAsync(ct));
    }

    private static async Task<IResult> InvoiceSummary(Guid tenant,Guid invoice,CommercialDbContext db,TenantAccess access,ClaimsPrincipal user,HttpContext http,IConfiguration config,CancellationToken ct)
    {
        http.Response.Headers.CacheControl="private, no-store";
        if(!await Allowed(access,user,tenant,ct))return Results.NotFound();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        var row=await db.Invoices.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant&&x.Id==invoice,ct);
        if(row is null)return Results.NotFound();
        var paid=await db.Payments.Where(x=>x.TenantId==tenant&&x.InvoiceId==invoice).SumAsync(x=>x.Amount,ct);
        var pending=await db.PaymentIntents.AsNoTracking().AnyAsync(x=>x.TenantId==tenant&&x.InvoiceId==invoice&&x.Status=="Pending",ct);
        var balance=row.Amount-paid;
        await tx.CommitAsync(ct);
        return Results.Ok(new{row.Id,row.SubscriptionId,row.Currency,row.Amount,row.Status,row.IssuedUtc,row.DueUtc,
            recordedPayments=paid,remainingBalance=balance,requiresReconciliation=balance<0||(string.Equals(row.Status, "Paid", StringComparison.Ordinal)&&balance!=0),
            pendingIntent=pending,canRecordManualPayment=user.IsInRole("Admin")&&string.Equals(row.Status, "Issued", StringComparison.Ordinal)&&balance>0&&!pending,
            paymentIntentEnabled=config.GetValue<bool>("Commerce:PaymentIntents:Enabled"),onlineCheckoutAvailable=false});
    }
    public sealed record PaymentRequest(decimal Amount, string Reference);
    private static async Task<IResult> Pay(Guid tenant, Guid invoice, PaymentRequest input, CommercialDbContext db,
        TenantAccess access, ClaimsPrincipal user, CancellationToken ct)
    {
        if (!await Allowed(access, user, tenant, ct)) return Results.NotFound();
        if (input.Amount <= 0 || decimal.Round(input.Amount,4) != input.Amount ||
            string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Length > 150 ||
            !long.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, System.Globalization.CultureInfo.InvariantCulture, out var uid) || uid<=0) return Results.BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var row = await db.Invoices.SingleOrDefaultAsync(x => x.TenantId == tenant && x.Id == invoice, ct);
        if (row is null) return Results.NotFound();
        if(!MoneyPolicy.Valid(row.Currency,input.Amount)) return Results.BadRequest();
        var old = await db.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.Reference == input.Reference, ct);
        if (old is not null) return old.TenantId == tenant && old.InvoiceId == invoice && old.Amount == input.Amount ? Results.NoContent() : Results.Conflict();
        if (!string.Equals(row.Status, "Issued", StringComparison.Ordinal)) return Results.Conflict();
        if(await db.PaymentIntents.AnyAsync(x=>x.TenantId==tenant && x.InvoiceId==invoice && x.Status=="Pending",ct)) return Results.Conflict("Payment intent pending.");
        var paid = await db.Payments.Where(x => x.TenantId == tenant && x.InvoiceId == invoice).SumAsync(x => x.Amount, ct);
        if (input.Amount > row.Amount - paid) return Results.BadRequest("Payment exceeds balance.");
        db.Payments.Add(new InvoicePayment { InvoiceId = invoice, TenantId = tenant, Amount = input.Amount,
            Currency = row.Currency, Reference = input.Reference, RecordedUtc = DateTimeOffset.UtcNow, RecordedByUserId = uid });
        if (paid + input.Amount == row.Amount) row.Status = "Paid";
        try{await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);}catch(DbUpdateException){return Results.Conflict();}
        return Results.NoContent();
    }

    private static async Task<(ChargeRule? Rule,ChargeBreakdown Breakdown,PromotionCoupon? Coupon,IResult? Error)> ResolveChargeAsync(CommercialDbContext db,Guid tenant,SubscriptionRequest input,Guid planId,string currency,string? country,decimal subtotal,CancellationToken ct)
    {
        ChargeRule? rule=null;
        ChargeBreakdown breakdown=new(subtotal,0,0,subtotal);
        PromotionCoupon? coupon=null;
        var selectedRule=input.ChargeRuleId;
        if(input.CouponCode is not null)
        {
            if(selectedRule is not null || !CouponEndpoints.ValidCode(input.CouponCode)) return (null,breakdown,null,Results.BadRequest());
            var code=input.CouponCode.ToUpperInvariant();
            var now=DateTimeOffset.UtcNow;
            coupon=await db.Coupons.SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Code==code && x.Enabled &&
                x.StartsUtc<=now && x.EndsUtc>now,ct);
            if(coupon is null) return (null,breakdown,null,Results.NotFound());
            if(coupon.UsedCount>=coupon.MaxUses) return (null,breakdown,null,Results.Conflict("Coupon exhausted."));
            selectedRule=coupon.RuleId;
        }
        if(selectedRule is Guid ruleId)
        {
            var now=DateTimeOffset.UtcNow;
            rule=await db.ChargeRules.AsNoTracking().SingleOrDefaultAsync(x=>x.TenantId==tenant && x.Id==ruleId &&
                x.PlanId==planId && x.Currency==currency && x.Country==country &&
                x.StartsUtc<=now && (x.EndsUtc==null || x.EndsUtc>now),ct);
            if(rule is null) return (null,breakdown,null,Results.NotFound());
            if(!ChargePolicy.TryCalculate(currency,subtotal,rule.DiscountKind,rule.DiscountValue,rule.TaxPercent,out breakdown))
                return (null,breakdown,null,Results.BadRequest());
            if(input.ExpectedFinalAmount!=breakdown.Total || !string.Equals(input.ExpectedCurrency, currency, StringComparison.Ordinal))
                return (null,breakdown,null,Results.Conflict("Final price changed."));
        }
        else if(input.ExpectedFinalAmount is decimal expected && expected!=subtotal) return (null,breakdown,null,Results.Conflict("Final price changed."));
        if(input.ExpectedCurrency is not null && !string.Equals(input.ExpectedCurrency, currency, StringComparison.Ordinal) ||
            input.ExpectedAmount is decimal expectedBase && expectedBase!=subtotal) return (null,breakdown,null,Results.Conflict("Price changed."));
        return (rule,breakdown,coupon,null);
    }

    private static async Task<(string? Country,string Currency,decimal Monthly,IResult? Error)> ResolvePriceAsync(CommercialDbContext db,Guid tenant,SubscriptionRequest input,string defaultCurrency,decimal defaultMonthly,CancellationToken ct)
    {
        string? country=null;
        var currency=defaultCurrency;
        var monthly=defaultMonthly;
        if(input.PriceId is Guid priceId)
        {
            var now=DateTimeOffset.UtcNow;
            var price=await db.RegionalPrices.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==priceId && x.PlanId==input.PlanId &&
                x.StartsUtc<=now && (x.EndsUtc==null || x.EndsUtc>now),ct);
            if(price is null) return (country,currency,monthly,Results.NotFound());
            // PlatformAdmin explicitly selects a price; no untrusted buyer-country inference.
            country=price.Country; currency=price.Currency; monthly=price.MonthlyPrice;
            if(input.ExpectedAmount is null || !string.Equals(input.ExpectedCurrency, currency, StringComparison.Ordinal) || input.ExpectedAmount!=monthly*input.Months)
                return (country,currency,monthly,Results.Conflict("Price changed."));
        }
        if(!await MarketEndpoints.EligibleAsync(db,tenant,country,currency,ct)) return (country,currency,monthly,Results.Conflict("Market not enabled."));
        return (country,currency,monthly,null);
    }
}
