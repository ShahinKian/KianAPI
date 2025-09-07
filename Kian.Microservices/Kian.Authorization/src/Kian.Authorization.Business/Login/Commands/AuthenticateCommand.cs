using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.Authorization.Business.Login.Commands;

public class AuthenticateCommand:IRequest<Result<bool>>
{
    
}
