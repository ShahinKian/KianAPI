using System.Data;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Context;
using Kian.Core.Extentions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kian.Authorization.DataAccess.Context;

public class AuthDbInitializer : IApplicationDbInitializer
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ILogger<AuthDbInitializer> _logger;

    public AuthDbInitializer(IServiceScopeFactory serviceScopeFactory, ILogger<AuthDbInitializer> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _logger = logger;
    }

    public void Initialize()
    {
        _serviceScopeFactory.RunScopedService<AuthDbContext>(context => context.Database.Migrate());
    }

    public void SeedData()
    {
        using var strategyScope = _serviceScopeFactory.CreateScope();
        var strategy = strategyScope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.CreateExecutionStrategy();
        // A fresh context for every retry, and a serializable transaction to prevent
        // competing first-start instances from creating separate initial admins.
        var outcome = strategy.Execute(SeedOnce);
        switch (outcome)
        {
            case BootstrapOutcome.Created:
                _logger.LogInformation("Authorization bootstrap: initial admin created with Admin role.");
                break;
            case BootstrapOutcome.MissingConfiguration:
                _logger.LogWarning("Authorization bootstrap skipped: user database is empty. Set BootstrapAdmin:Password (8-1024 characters) and BootstrapAdmin:PhoneNumber (11 digits starting with 09) before starting Authorization.");
                break;
            case BootstrapOutcome.ExistingWithoutAdmin:
                _logger.LogWarning("Authorization bootstrap skipped: users already exist but no active Admin was found. An authorized recovery procedure is required; existing accounts are not modified.");
                break;
            default:
                _logger.LogInformation("Authorization bootstrap skipped: user database already contains an active Admin.");
                break;
        }
    }

    private BootstrapOutcome SeedOnce()
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        using var transaction = context.Database.BeginTransaction(IsolationLevel.Serializable);

        var adminRole = EnsureRole(context, "Admin", "مدیریت سایت");
        EnsureRole(context, "ManualUser", "کاربر سایت");

        // Includes soft-deleted users. Never create or promote another admin in
        // an initialized identity database merely by setting startup credentials.
        BootstrapOutcome outcome;
        if (context.Users.IgnoreQueryFilters().Any())
        {
            outcome = context.UserRoles.Any(x => x.Role.RoleName == "Admin" && x.User.IsActive && !x.User.IsDeleted)
                ? BootstrapOutcome.ExistingAdmin : BootstrapOutcome.ExistingWithoutAdmin;
        }
        else
        {
            outcome = CreateInitialAdmin(context, configuration, adminRole);
        }

        context.SaveChanges();
        transaction.Commit();
        return outcome;
    }

    private static Role EnsureRole(AuthDbContext context, string name, string description)
    {
        var role = context.Roles.FirstOrDefault(x => x.RoleName == name);
        if (role is not null)
            return role;
        role = new Role { RoleName = name, Description = description, PublicId = Guid.NewGuid() };
        context.Roles.Add(role);
        return role;
    }

    private static BootstrapOutcome CreateInitialAdmin(AuthDbContext context, IConfiguration configuration, Role adminRole)
    {
        var password = configuration["BootstrapAdmin:Password"];
        var phone = configuration["BootstrapAdmin:PhoneNumber"]?.Trim();
        if (string.IsNullOrWhiteSpace(password) && string.IsNullOrWhiteSpace(phone))
            return BootstrapOutcome.MissingConfiguration;
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 8 or > 1024 ||
            phone is not { Length: 11 } || !phone.StartsWith("09", StringComparison.Ordinal) || !phone.All(char.IsAsciiDigit))
            throw new InvalidOperationException("Invalid BootstrapAdmin configuration: specify an 8-1024 character password and an Iranian mobile number (11 ASCII digits starting with 09).");

        var user = new User
        {
            PublicId = Guid.NewGuid(),
            Username = "admin",
            SerialNumber = Guid.NewGuid().ToString("N"),
            FisrtName = "مدیریت",
            LastName = "سایت",
            PhoneNumberConfirmed = false,
            EmailConfirmed = false,
            PhoneNumber = phone,
            IsActive = true
        };
        user.PasswordHashed = new PasswordHasher<User>().HashPassword(user, password);
        // EF fixes the generated foreign keys for both entities in the same save.
        user.UserRoles.Add(new UserRole { User = user, Role = adminRole });
        context.Users.Add(user);
        return BootstrapOutcome.Created;
    }

    private enum BootstrapOutcome
    {
        Created,
        MissingConfiguration,
        ExistingAdmin,
        ExistingWithoutAdmin
    }
}
