using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Business.ProgramSectionTypes.Query;
using Kian.InternetRadio.Business.ProgramSectionTypes.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramSectionTypes.QueryHandler;

public record ProgramSectionTypeQueryHandler :
IRequestHandler<ProgramSectionTypeQuery, Result<List<SelectListItemModel>>>
{
    private readonly IProgramSectionTypeService _programSectionTypeService;
    private readonly IMapper _mapper;

    public ProgramSectionTypeQueryHandler(
        IProgramSectionTypeService programSectionTypeService,
        IMapper mapper)
    {
        _programSectionTypeService = programSectionTypeService;
        _mapper = mapper;
    }

    public async Task<Result<List<SelectListItemModel>>> Handle(ProgramSectionTypeQuery request, CancellationToken cancellationToken)
    {
        var resultItems=await _programSectionTypeService.GetAllQueryable()
        .ProjectTo<SelectListItemModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);

        return Result.Success(resultItems);
        
    }
}
