using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Authorization.Business.Login.Models;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using MediatR;

namespace Kian.Authorization.Business.Login.Commands;

public record RefreshTokenCommand(Token model):
IRequest<Result<RefreshTokenViewModel>>
{
    
}
