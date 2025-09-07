using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess.Context;
using Kian.Core.Extentions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kian.Authorization.DataAccess.Context;

public class AuthDbInitializer : IApplicationDbInitializer
{
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public AuthDbInitializer(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    public void Initialize()
    {
        _serviceScopeFactory.RunScopedService<AuthDbContext>(context=>
        {
            context.Database.Migrate();
        });
    }

    public void SeedData()
    {
        _serviceScopeFactory.RunScopedService<AuthDbContext>(context=>
        {
            //Seed Roles
            var roles=new List<Role>();
            roles.Add(new Role{RoleName="Admin",Description="مدیریت سایت",PublicId=Guid.NewGuid()});
            roles.Add(new Role{RoleName="ManualUser",Description="کاربر سایت",PublicId=Guid.NewGuid()});

             if(!context.Roles.Any())
             {
                context.Roles.AddRange(roles);
                context.SaveChanges();
             }

             //Seed Users
             var passwordHasher = new PasswordHasher<object>();
             var hashedPassword=passwordHasher.HashPassword(null,"3262148");
             var addUser=new User{
                PublicId=Guid.NewGuid(),
                Username ="admin",
                SerialNumber = Guid.NewGuid().ToString(format: "N"),
                PasswordHashed=hashedPassword,
                FisrtName="مدیریت",
                LastName="سایت",
                PhoneNumberConfirmed=true,
                Email="text@test.com",
                PhoneNumber="09121234567",
                EmailConfirmed=true,
                IsActive=true                
             };

             if(!context.Users.Any())
             {
                var user=context.Users.Add(addUser);
                context.SaveChanges();
                
                var role=context.Roles.FirstOrDefault(x=>x.RoleName=="Admin");
                if(role != null)
                {
                    context.UserRoles.Add(new UserRole{UserId=user.Entity.Id,RoleId=role.Id});
                    context.SaveChanges();
                }
                
             }
        });
       
    }
}
