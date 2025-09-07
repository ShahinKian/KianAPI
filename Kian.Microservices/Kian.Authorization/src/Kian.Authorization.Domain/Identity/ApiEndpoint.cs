using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.Authorization.Domain.Identity;

public class ApiEndpoint : BaseEntity
{
    public string Route { get; set; }// "api/users"
    public HttpMethod HttpMethod { get; set; } //"GET","POST"
    public long PermissionId { get; set; } 
    public virtual Permission Permission{ get; set; }
}
