using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Tags.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Tags.Commands;

public record CreateTagCommand(AddTagViewModel addModel):
IRequest<Result<long>>
{
    
}
