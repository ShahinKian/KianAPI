using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using MediatR;

namespace Kian.InternetRadio.Business.SeriesContents.Commands;

public record DeleteSeriesCommand(Guid id):IRequest<Result>
{
   
}
