using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.VodCenters.Commands;
using Kian.InternetRadio.Business.VodCenters.Services;
using MediatR;

namespace Kian.InternetRadio.Business.VodCenters.CommandHandlers;

public class DeleteVodCenterCommandHandler : IRequestHandler<DeleteVodCenterCommand, Result>
{
    private readonly IVodCenterService _vodCenterService;


    public DeleteVodCenterCommandHandler(IVodCenterService vodCenterService)
    {
        _vodCenterService = vodCenterService;
    }

    public async Task<Result> Handle(DeleteVodCenterCommand request, CancellationToken cancellationToken)
    {
        var findVodCenter=await _vodCenterService.GetByPublicIdAsync(request.id);
        if(findVodCenter is null) return Result.Failure(RadioErrors.FindProgram(request.id));

        await _vodCenterService.DeleteByPublicIdAsync(request.id);
        return Result.Success();
    }
}
