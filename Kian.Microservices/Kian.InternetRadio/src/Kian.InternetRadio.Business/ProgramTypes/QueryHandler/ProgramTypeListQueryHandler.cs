using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramTypes.Models;
using Kian.InternetRadio.Business.ProgramTypes.Query;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramTypes.QueryHandler;

public record ProgramTypeListQueryHandler :
IRequestHandler<ProgramTypeListQuery, Result<List<ProgramTypeViewModel>>>
{
    private readonly IProgramTypeService _programTypeService;
    private readonly IMapper _mapper;

    public ProgramTypeListQueryHandler(IProgramTypeService programTypeService,IMapper mapper)
    {
        _programTypeService = programTypeService;
        _mapper = mapper;
    }

    public async Task<Result<List<ProgramTypeViewModel>>> Handle(ProgramTypeListQuery request, CancellationToken cancellationToken)
    {
        var programTypeItems=await _programTypeService.GetAllQueryable()
        .ProjectTo<ProgramTypeViewModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);
        
        return Result.Success(programTypeItems);
    }
}
