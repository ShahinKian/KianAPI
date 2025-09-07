using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.SeriesContents.Models;
using MediatR;

namespace Kian.InternetRadio.Business.SeriesContents.Query;

public record ListSeriesContentQuery(int pageNumber,int pageSize):
  IRequest<Result<PagedList<SeriesViewModel>>>
{
   
}
