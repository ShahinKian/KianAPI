using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.LiveStreams.Models;
using MediatR;

namespace Kian.InternetRadio.Business.LiveStreams.Query;

public record LiveStreamByIdQuery(Guid liveStreamId):
IRequest<Result<LiveStreamViewModel>>
{
   
}
