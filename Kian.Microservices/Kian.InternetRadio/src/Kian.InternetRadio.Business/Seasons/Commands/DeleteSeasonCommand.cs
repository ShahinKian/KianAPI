using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.Commands;

public record DeleteSeasonCommand(Guid id):IRequest<Result>
{
   
}
