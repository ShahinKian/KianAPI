using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.VodCenters.Commands;

public record DeleteVodCenterCommand(Guid id):
IRequest<Result>
{
    
}
