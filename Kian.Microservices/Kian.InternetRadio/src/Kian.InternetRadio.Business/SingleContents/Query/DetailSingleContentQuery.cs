using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.SingleContents.Models;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.Query;

public record DetailSingleContentQuery(Guid publicId)
:IRequest<Result<SingleViewModel>>
{
    
}
