using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Seasons.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Seasons.Query;

public record ListSeasonQuery(int pageNumber,int pageSize):
  IRequest<Result<PagedList<SeasonViewModel>>>
{
   
}
