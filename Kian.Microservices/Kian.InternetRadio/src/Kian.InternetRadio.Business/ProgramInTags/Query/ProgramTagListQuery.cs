using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramInTags.Query;

public record ProgramTagListQuery(Guid programId):
IRequest<Result<List<ProgramTagViewModel>>>
{
   
}
