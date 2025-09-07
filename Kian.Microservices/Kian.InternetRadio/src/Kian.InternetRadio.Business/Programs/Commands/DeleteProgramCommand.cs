using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.Programs.Commands;

public record DeleteProgramCommand(Guid id):IRequest<Result>
{
    
}
