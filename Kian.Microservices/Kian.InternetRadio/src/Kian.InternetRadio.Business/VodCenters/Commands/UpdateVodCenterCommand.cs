using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.VodCenters.Models;
using MediatR;

namespace Kian.InternetRadio.Business.VodCenters.Commands;

public record UpdateVodCenterCommand(EditVodCenterViewModel model)
:IRequest<Result>
{
    
}
