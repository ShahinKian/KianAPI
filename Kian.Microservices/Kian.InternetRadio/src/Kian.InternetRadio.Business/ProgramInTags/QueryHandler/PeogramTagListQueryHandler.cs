using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramInTags.Models;
using Kian.InternetRadio.Business.ProgramInTags.Query;
using Kian.InternetRadio.Business.ProgramInTags.Services;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.ProgramInTags.QueryHandler;

public record PeogramTagListQueryHandler :
IRequestHandler<ProgramTagListQuery, Result<List<ProgramTagViewModel>>>
{
    private readonly IProgramTagService _programTagService;
    private readonly IProgramService _programService;
    private readonly IMapper _mapper;

    public PeogramTagListQueryHandler(IProgramTagService programTagService,IProgramService programService,IMapper mapper)
    {
        _programTagService = programTagService;
        _programService = programService;
        _mapper = mapper;
    }

    public async Task<Result<List<ProgramTagViewModel>>> Handle(ProgramTagListQuery request, CancellationToken cancellationToken)
    {
        var programId = await _programService.FindBaseId(request.programId);
        var programTagItems=_programTagService.GetAllQueryable()
        .Where(x=>x.ProgramId==programId).AsQueryable();

        var resultProgramTag=await programTagItems
        .ProjectTo<ProgramTagViewModel>(_mapper.ConfigurationProvider)
        .ToListAsync(cancellationToken);

        return Result.Success(resultProgramTag);
    }
}
