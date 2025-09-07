using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess;

namespace Kian.Authorization.Business.Services;

public interface IRoleService:IEntityRepository<Role>
{
    Task<List<Role>> FindUserRolesAsync(long userId);
    Task<bool> IsUserInRoleAsync(long userId, string roleName);
    Task<List<User>> FindUsersInRoleAsync(string roleName);
}
