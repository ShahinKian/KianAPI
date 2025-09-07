using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.MediaFiles.Commands;

public record DeleteMediaFileCommand(Guid id):IRequest<Result>
{
   
}
