using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramEpisodes.Models;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Commands;

public record CreateProgramEpisodeCommand(
    AddProgramEpisodeViewModel addModel):
IRequest<Result>
{
   
}
