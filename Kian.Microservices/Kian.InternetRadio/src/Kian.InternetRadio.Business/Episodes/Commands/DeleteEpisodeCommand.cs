using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.Episodes.Commands;

public record DeleteEpisodeCommand(Guid id):IRequest<Result>
{
   
}
