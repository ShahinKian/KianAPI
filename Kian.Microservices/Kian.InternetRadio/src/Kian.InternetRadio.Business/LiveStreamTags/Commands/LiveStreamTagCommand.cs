using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using MediatR;

namespace Kian.InternetRadio.Business.LiveSteamTags.Commands;

public record LiveStreamTagCommand(AddLiveStreamTagViewModel addModel):
IRequest<Result>
{
    
}

