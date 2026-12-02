using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.VodCenters.Commands;
using Kian.InternetRadio.Business.VodCenters.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.VodCenters.CommandHandlers;

public class CreateVodCenterCommandHandler : IRequestHandler<CreateVodCenterCommand, Result>
{
    private readonly IVodCenterService _vodCenterService;
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;

    public CreateVodCenterCommandHandler(IVodCenterService vodCenterService,
    ICompanyService companyService,
    IMapper mapper)
    {
        _vodCenterService = vodCenterService;
        _companyService = companyService;
        _mapper = mapper;
    }

    public async Task<Result> Handle(CreateVodCenterCommand request, CancellationToken cancellationToken)
    {
        var companyId = await _companyService.FindBaseId(request.model.CompanyId);
        var mappedVodCenter = _mapper.Map<VodCenter>(request.model);
        mappedVodCenter.CompanyId = companyId;

        await _vodCenterService.AddAsync(mappedVodCenter);
        return Result.Success();
    }
}
