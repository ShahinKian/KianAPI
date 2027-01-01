#nullable enable
using System.Data;
using Kian.Authorization.DataAccess.Context;
using Kian.Authorization.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Kian.Authorization.Api.Endpoints;

internal static class PlatformUserEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/v1/Auth/users").RequireAuthorization("Admin");
        group.MapGet("/", List);
        group.MapPost("/", Create);
    }

    private static async Task<IResult> List(AuthDbContext db, HttpContext http, CancellationToken ct,
        string? search = null, int page = 1, int size = 25)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (page is < 1 or > 100000 || size is < 1 or > 100 || search?.Length > 100)
            return Results.BadRequest();
        var query = db.Users.AsNoTracking().Where(x => !x.IsDeleted);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.Username.StartsWith(term) || x.FisrtName.StartsWith(term) ||
                x.LastName.StartsWith(term) || x.PhoneNumber.StartsWith(term));
        }
        var rows = await query.OrderBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.Id, x.PublicId, x.Username, FirstName = x.FisrtName, x.LastName,
                x.PhoneNumber, x.IsActive, IsPlatformAdmin = x.UserRoles.Any(r => r.Role.RoleName == "Admin") })
            .ToListAsync(ct);
        return Results.Ok(rows);
    }

    internal sealed record CreateRequest(string Username, string FirstName, string LastName, string PhoneNumber, string Password);

    private static bool Valid(CreateRequest input) =>
        !string.IsNullOrWhiteSpace(input.Username) && input.Username.Trim().Length is >= 3 and <= 200 &&
        input.Username.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') &&
        !string.IsNullOrWhiteSpace(input.FirstName) && input.FirstName.Length <= 200 &&
        !string.IsNullOrWhiteSpace(input.LastName) && input.LastName.Length <= 200 &&
        input.PhoneNumber is { Length: 11 } && input.PhoneNumber.StartsWith("09", StringComparison.Ordinal) &&
        input.PhoneNumber.All(char.IsAsciiDigit) && !string.IsNullOrWhiteSpace(input.Password) &&
        input.Password.Length is >= 8 and <= 1024;

    private static async Task<IResult> Create(CreateRequest input, AuthDbContext db, IServiceScopeFactory scopes, CancellationToken ct)
    {
        if (!Valid(input)) return Results.BadRequest();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return await CreateOnce(input, scope.ServiceProvider.GetRequiredService<AuthDbContext>(), ct);
        });
    }

    private static async Task<IResult> CreateOnce(CreateRequest input, AuthDbContext db, CancellationToken ct)
    {
        var username = input.Username.Trim();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (await db.Users.IgnoreQueryFilters().AnyAsync(x => x.Username == username || x.PhoneNumber == input.PhoneNumber, ct))
            return Results.Conflict("Username or phone already exists.");
        var role = await db.Roles.SingleOrDefaultAsync(x => x.RoleName == "ManualUser", ct);
        if (role is null) return Results.Problem("Default account role is not initialized.", statusCode: 503);
        var user = new User
        {
            PublicId = Guid.NewGuid(), Username = username, FisrtName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(), PhoneNumber = input.PhoneNumber, IsActive = true,
            SerialNumber = Guid.NewGuid().ToString("N")
        };
        user.PasswordHashed = new PasswordHasher<User>().HashPassword(user, input.Password);
        user.UserRoles.Add(new UserRole { User = user, Role = role });
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return Results.Conflict("Username or phone already exists.");
        }
        return Results.Created("/api/v1/Auth/users/", new { user.Id, user.PublicId, user.Username });
    }
}
