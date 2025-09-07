using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.LiveStreams.Commands;

public record DeleteLiveStreamCommand(Guid id):
IRequest<Result>
{
   
}
