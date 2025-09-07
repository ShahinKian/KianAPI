using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramTypes.Commands;

public record DeleteProgramTypeCommand(Guid Id):
IRequest<Result>
{
   
}
