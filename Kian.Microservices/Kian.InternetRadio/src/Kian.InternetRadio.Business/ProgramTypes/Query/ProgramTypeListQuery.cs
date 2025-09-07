using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramTypes.Models;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramTypes.Query;

public record ProgramTypeListQuery:
IRequest<Result<List<ProgramTypeViewModel>>>
{
   
}
