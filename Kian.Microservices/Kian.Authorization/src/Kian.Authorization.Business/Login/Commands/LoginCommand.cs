using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Models;
using Kian.Core;
using MediatR;

namespace Kian.Authorization.Business.Login.Commands;

public record LoginCommand(LoginViewModel model):
IRequest<Result<LoginResultViewModel>>
{
    
}
