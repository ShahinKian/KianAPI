using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Commands;

public record DeleteProgramEpisodeCommand(Guid id):
IRequest<Result>
{
   
}
