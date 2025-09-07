using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.Programs.Models;
using Kian.InternetRadio.Business.Programs.Query;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Programs.QueryHandler;

public record ProgramListQueryHandler :
IRequestHandler<ProgramListQuery, Result<PagedList<ProgramViewModel>>>
{
    private readonly IProgramService _programService;
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;

    public ProgramListQueryHandler(IProgramService programService,ICompanyService companyService, IMapper mapper)
    {
        _programService = programService;
        _companyService = companyService;
        _mapper = mapper;
    }

    public async Task<Result<PagedList<ProgramViewModel>>> Handle(ProgramListQuery request, CancellationToken cancellationToken)
    {
       
        var selectedItems = _programService.GetAllQueryable();
        if (request.radioId.HasValue && request.radioId.Value!=Guid.Empty)
        {
             var companyId = await _companyService.FindBaseId(request.radioId.Value);
            selectedItems = selectedItems.Where(x => x.CompanyId == companyId).AsQueryable();
        }

        var resultItems = selectedItems
        .ProjectTo<ProgramViewModel>(_mapper.ConfigurationProvider);

        var pagedQuery = await resultItems.ToPagedListAsync(request.pageNumber, request.pageSize, cancellationToken);

        return Result.Success(pagedQuery);
    }
}
