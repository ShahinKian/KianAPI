using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Episodes.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Episodes.Query;

public record DetailEpisodeQuery(Guid publicId)
:IRequest<Result<EpisodeViewModel>>
{
    
}
