using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Domain.Entities;
using Kian.Core.DataAccess;
using Microsoft.EntityFrameworkCore;

namespace Kian.Authorization.Business.Services;

public class RoleService : EntityRepository<Role>, IRoleService
{
    private readonly DbSet<User> _users;
    public RoleService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
        _users = _unitOfWork.Set<User>();
    }

    public Task<List<Role>> FindUserRolesAsync(long userId)
    {
        var userRolesQuery = from role in _entity
                             from userRoles in role.UserRoles
                             where userRoles.UserId == userId
                             select role;

        return userRolesQuery.OrderBy(x => x.RoleName).ToListAsync();
    }

    public Task<List<User>> FindUsersInRoleAsync(string roleName)
    {
        var roleUserIdsQuery = from role in _entity
                               where role.RoleName == roleName
                               from user in role.UserRoles
                               select user.UserId;
        return _users.Where(user => roleUserIdsQuery.Contains(user.Id))
            .ToListAsync();
    }

    public async Task<bool> IsUserInRoleAsync(long userId, string roleName)
    {
        var userRolesQuery = from role in _entity
                             where role.RoleName == roleName
                             from user in role.UserRoles
                             where user.UserId == userId
                             select role;
        var userRole = await userRolesQuery.FirstOrDefaultAsync();
        return userRole != null;
    }
}
