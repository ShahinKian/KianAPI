using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.VodCenters.Models;
using MediatR;

namespace Kian.InternetRadio.Business.VodCenters.Query;

public class SelectListVodCenterQuery:
IRequest<Result<List<SelectListItemModel>>>
{
    
}
