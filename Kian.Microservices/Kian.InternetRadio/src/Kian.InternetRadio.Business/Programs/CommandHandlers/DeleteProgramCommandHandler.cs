using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Business.Programs.Commands;
using Kian.InternetRadio.Business.Programs.Services;
using MediatR;

namespace Kian.InternetRadio.Business.Programs.CommandHandlers;

public record DeleteProgramCommandHandler :
IRequestHandler<DeleteProgramCommand, Result>
{
    private readonly IProgramService _programService;

    public DeleteProgramCommandHandler(IProgramService programService)
    {
        _programService = programService;
    }

    public async Task<Result> Handle(DeleteProgramCommand request, CancellationToken cancellationToken)
    {
        var findProgram=await _programService.GetByPublicIdAsync(request.id);
        if(findProgram is null) return Result.Failure(RadioErrors.FindProgram(request.id));

        await _programService.DeleteByPublicIdAsync(request.id);

        return Result.Success();
    }
}
