using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.MediaFiles.Models;
using MediatR;

namespace Kian.InternetRadio.Business.MediaFiles.Commands;

public record UpdateMediaFileCommand(EditMediaFileViewModel model)
:IRequest<Result>
{
   
}
