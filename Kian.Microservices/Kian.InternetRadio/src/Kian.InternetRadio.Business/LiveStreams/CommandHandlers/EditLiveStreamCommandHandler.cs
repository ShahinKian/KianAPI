using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.Companies.Services;
using Kian.InternetRadio.Business.LiveSteamTags.Commands;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using Kian.InternetRadio.Business.LiveSteamTags.Services;
using Kian.InternetRadio.Business.LiveStreams.Commands;
using Kian.InternetRadio.Business.LiveStreams.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.LiveStreams.CommandHandlers;

public record EditLiveStreamCommandHandler :
IRequestHandler<EditLiveStreamCommand, Result>
{
    private readonly ILiveStreamService _liveStreamService;
    private readonly ICompanyService _companyService;
    private readonly ILiveStreamTagService _streamTagService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;
    private readonly ISender _sender;

    public EditLiveStreamCommandHandler(
        ILiveStreamService liveStreamService,
        ICompanyService companyService,
        ILiveStreamTagService streamTagService,
        IMapper mapper,
        IFileUpladService fileUpladService, ISender sender)
    {
        _liveStreamService = liveStreamService;
        _companyService = companyService;
        _streamTagService = streamTagService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
        _sender = sender;
    }

    public async Task<Result> Handle(EditLiveStreamCommand request, CancellationToken cancellationToken)
    {
        var findLiveStream = await _liveStreamService.GetByPublicIdAsync(request.editModel.PublicId);

        if (findLiveStream is null) return Result.Failure(RadioErrors.FindLiveStream(request.editModel.PublicId));

        //Get companyId
        var companyId = await _companyService.FindBaseId(request.editModel.RadioId);
        if (companyId <= 0) return Result.Failure(RadioErrors.ModelIsNUll(nameof(companyId)));

        findLiveStream.CompanyId = companyId;

        //check is exist poster file 
        if (request.editModel.PosterFile.HasFile())
        {
            var resultPoster = await _fileUpladService
            .FileUpload(request.editModel.PosterFile, "LiveStreams");
            if (!string.IsNullOrEmpty(resultPoster))
            {
                request.editModel.PosterFilePath = resultPoster;
            }

        }
        else
        {
            request.editModel.PosterFilePath = findLiveStream.PosterFilePath;
        }

        if (request.editModel.TagNames.Count > 0)
        {
            //get old tags
            var getOldTad = await _streamTagService.GetAllQueryable()
            .Where(x => x.LiveStreamId == findLiveStream.Id)
            .ToListAsync();
            //remove all old tag with livestream
            _streamTagService.DeleteAll(getOldTad);
            var editTags = new AddLiveStreamTagViewModel
            {
                LiveStreamId = findLiveStream.Id,
                TagNames = request.editModel.TagNames
            };

            var liveTagResult = await _sender.Send(new LiveStreamTagCommand(editTags));
            if (liveTagResult.IsFailure) return liveTagResult;
        }
        _mapper.Map(request.editModel, findLiveStream);

        return Result.Success();
    }
}
