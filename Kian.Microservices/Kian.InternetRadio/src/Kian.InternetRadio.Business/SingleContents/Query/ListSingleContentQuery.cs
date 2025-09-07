using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.SingleContents.Models;
using MediatR;

namespace Kian.InternetRadio.Business.SingleContents.Query;

public record ListSingleContentQuery(int pageNumber,int pageSize):
  IRequest<Result<PagedList<SingleViewModel>>>
{
   
}
