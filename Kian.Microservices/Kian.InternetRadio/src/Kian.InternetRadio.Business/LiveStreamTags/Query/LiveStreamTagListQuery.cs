using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.LiveSteamTags.Query;

public record LiveStreamTagListQuery(Guid liveStreamId):
IRequest<Result<List<LiveStreamTagViewModel>>>
{
   
}
