using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.Programs.Query;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Programs.QueryHandler;

public record SelectProgramQueryHandler :
IRequestHandler<SelectProgramQuery, Result<List<SelectListItemModel>>>
{
    private readonly IProgramService _programService;
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;

    public SelectProgramQueryHandler(IProgramService programService,ICompanyService companyService,IMapper mapper)
    {
        _programService = programService;
        _companyService = companyService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(SelectProgramQuery request, CancellationToken cancellationToken)
    {
        var selectedItems=_programService.GetAllQueryable();
        if(request.radioId!=Guid.Empty)
        {
            var companyId = await _companyService.FindBaseId(request.radioId.Value);
            selectedItems=selectedItems.Where(x=>x.CompanyId==companyId).AsQueryable();
        }
        var resulItems=await selectedItems
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);
        
        return Result.Success(resulItems);
    }
}
