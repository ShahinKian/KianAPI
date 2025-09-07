using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Kian.Authorization.Business.Services;

public class UserService : EntityRepository<User>, IUserService
{
    private readonly IHttpContextAccessor _contextAccessor;

    public UserService(IUnitOfWork unitOfWork,
    IHttpContextAccessor contextAccessor 
    ) : base(unitOfWork)
    {
        _contextAccessor = contextAccessor;
    }

    public Task<(bool Succeeded, string Error)> ChangePasswordAsync(User user, string currentPassword, string newPassword)
    {
        throw new NotImplementedException();
    }

    public async Task<bool> CheckLogin(string username, string password)
    {
        var user=await FindUserAsync(username);
        if(user is null) return false;
        var passwordHasher = new PasswordHasher<object>();
        var result=passwordHasher.VerifyHashedPassword(null,
        user.PasswordHashed,
        password);
        if(result==PasswordVerificationResult.Success)
        {
          return true;
        }
        return false;
    }

    public Task<User> FindUserAsync(string username)
    {

        return _entity.FirstOrDefaultAsync(x=>x.Username==username);
    }

    public ValueTask<User> FindUserAsync(long userId)=>_entity.FindAsync(userId);


    public ValueTask<User> GetCurrentUserAsync()
    {
        var userId=GetCurrentUserId();
        return FindUserAsync(userId);
    }

    public long GetCurrentUserId()
    {
        var claimIdentity=_contextAccessor.HttpContext?.User.Identity as ClaimsIdentity;
        var userDataClaim=claimIdentity?.FindFirst(ClaimTypes.UserData);
        var userId=userDataClaim.Value;

        return string.IsNullOrWhiteSpace(userId)
        ?0
        :long.Parse(userId,NumberStyles.Number,CultureInfo.InvariantCulture);
    }

    public async Task<string> GetSerialNumberAsync(long userId)
    {
        var user=await FindUserAsync(userId);
        return user?.SerialNumber;
    }

    public async Task UpdateUserLastActivityDateAsync(long userId)
    {
        var user=await FindUserAsync(userId);
        if(user is null)
        {
            return;
        }
        if(user.LastLoginDateUtc!=null)
        {
            var updateLastActivityDate=TimeSpan.FromMinutes(value:2);
            var currentUtc=DateTimeOffset.UtcNow;
            var timeElapsed=currentUtc.Subtract(user.LastLoginDateUtc.Value);
            if(timeElapsed <updateLastActivityDate)
            {
                return;
            }
        }
        user.LastLoginDateUtc=DateTimeOffset.UtcNow;
        await _unitOfWork.SaveChangesAsync();
    }
}
