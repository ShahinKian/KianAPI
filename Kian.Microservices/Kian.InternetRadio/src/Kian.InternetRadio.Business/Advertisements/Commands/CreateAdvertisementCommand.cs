using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Advertisements.Models;
using MediatR;

namespace Kian.InternetRadio.Business.Advertisements.Commands;

public record CreateAdvertisementCommand(
    AddAdvertisementViewModel model
):IRequest<Result>
{

}
