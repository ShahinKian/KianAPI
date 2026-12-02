using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Azure.Core;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.VodCenters.Commands;
using Kian.InternetRadio.Business.VodCenters.Services;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Kian.InternetRadio.Business.VodCenters.CommandHandlers;

public class UpdateVodCenterCommandHandler :
IRequestHandler<UpdateVodCenterCommand, Result>
{
    private readonly IVodCenterService _vodCenterService;
    private readonly IMapper _mapper;
    private readonly ICompanyService _companyService;

    public UpdateVodCenterCommandHandler(IVodCenterService vodCenterService,
    IMapper mapper,
    ICompanyService companyService)
    {
        _vodCenterService = vodCenterService;
        _mapper = mapper;
        _companyService = companyService;
    }

    public async Task<Result> Handle(UpdateVodCenterCommand request, CancellationToken cancellationToken)
    {
        var findVodCenter = await _vodCenterService.GetByPublicIdAsync(request.model.PublicId);
        if (findVodCenter is null) return Result.Failure(RadioErrors.FindRadio(request.model.PublicId));
        var findCompanyId = await _companyService.FindBaseId(request.model.CompanyId);
        findVodCenter.CompanyId = findCompanyId;
        _mapper.Map(request.model, findVodCenter);

        return Result.Success();
    }
}
