using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Models;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.ProgramEpisodeFiles.Commands;

public record CreateEpisodFileCommand(
    AddEpisodeFileViewModel AddModel)
:IRequest<Result>
{
    
}
