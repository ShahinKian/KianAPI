using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.Commands;

public record DeleteSingleCommand(Guid id):IRequest<Result>
{
   
}
