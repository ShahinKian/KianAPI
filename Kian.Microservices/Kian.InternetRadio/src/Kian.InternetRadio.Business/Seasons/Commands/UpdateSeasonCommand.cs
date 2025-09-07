using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Seasons.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.Commands;

public record UpdateSeasonCommand(EditSeasonViewModel model)
:IRequest<Result>
{
   
}
