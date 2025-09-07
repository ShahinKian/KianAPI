using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Context;
using Kian.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Kian.Authorization.DataAccess.Context;

public class AuthDbContext(DbContextOptions options):ProjectDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Ignore<BaseEntity>();
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AuthDbContext).Assembly);

    }

    public virtual DbSet<User> Users{get;set;}
    public virtual DbSet<Role> Roles{get;set;}
    public virtual DbSet<UserRole> UserRoles{get;set;}
    public virtual DbSet<UserToken> UserTokens{get;set;}
}
