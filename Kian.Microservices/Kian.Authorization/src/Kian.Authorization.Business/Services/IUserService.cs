using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess;

namespace Kian.Authorization.Business.Services;

public interface IUserService : IEntityRepository<User>
{
    Task<string> GetSerialNumberAsync(long userId);
    Task<User> FindUserAsync(string username);
    ValueTask<User> FindUserAsync(long userId);
    Task<bool> CheckLogin(string username,string password);
    Task UpdateUserLastActivityDateAsync(long userId);
    ValueTask<User> GetCurrentUserAsync();
    long GetCurrentUserId();
    Task<(bool Succeeded, string Error)> ChangePasswordAsync(User user, string currentPassword, string newPassword);
}
