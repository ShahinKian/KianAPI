using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Programs.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Programs.Query;

public record ProgramByIdQuery(Guid programId):
IRequest<Result<ProgramViewModel>>
{
   
}