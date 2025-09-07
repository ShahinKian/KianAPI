using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Models;
using Kian.Core;
using MediatR;

namespace Kian.Authorization.Business.Login.Query;

public class UserProfileQuery:
IRequest<Result<UserProfileViewModel>>
{
    
}
