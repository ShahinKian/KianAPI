using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.ProgramTypes.Commands;
using Kian.InternetRadio.Business.ProgramTypes.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.ProgramTypes.CommandHandlers;

public sealed record DeleteProgramTypeCommandHandler : IRequestHandler<DeleteProgramTypeCommand, Result>
{
    private readonly IProgramTypeService _programTypeService;

    public DeleteProgramTypeCommandHandler(IProgramTypeService programTypeService)
    {
        _programTypeService = programTypeService;
    }

    public async Task<Result> Handle(DeleteProgramTypeCommand request, CancellationToken cancellationToken)
    {
        var findProgramType=await _programTypeService.GetByPublicIdAsync(request.Id);
        if(findProgramType is null) return Result.Failure(RadioErrors.FindProgramType(request.Id));

        await _programTypeService.DeleteByPublicIdAsync(request.Id);
        return Result.Success();
    }
}
