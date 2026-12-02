using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramTypes.Commands;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramTypes.CommandHandlers;

public sealed record UpdateProgramTypeCommandHandler :IRequestHandler<UpdateProgramTypeCommand, Result>
{
    private readonly IProgramTypeService _programTypeService;
    private readonly IMapper _mapper;

    public UpdateProgramTypeCommandHandler(IProgramTypeService programTypeService,IMapper mapper)
    {
        _programTypeService = programTypeService;
        _mapper = mapper;
    }

    public async Task<Result> Handle(UpdateProgramTypeCommand request, CancellationToken cancellationToken)
    {
        var findProgramType=await _programTypeService.GetByPublicIdAsync(request.editModel.PublicId);
        if(findProgramType is null) return Result.Failure(RadioErrors.FindProgramType(request.editModel.PublicId));

        _mapper.Map(request.editModel,findProgramType);

        return Result.Success();
    }
}
