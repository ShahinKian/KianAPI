using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.LiveSteamTags.Commands;
using Kian.InternetRadio.Business.LiveSteamTags.Models;
using Kian.InternetRadio.Business.LiveStreams.Commands;
using Kian.InternetRadio.Business.LiveStreams.Services;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Business.CompanySchedules.Query;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;
using Kian.InternetRadio.Business.Companies.Services;

namespace Kian.InternetRadio.Business.LiveStreams.CommandHandlers;

public record CreateLiveStreamCommandHandler :
IRequestHandler<CreateLiveStreamCommand, Result>
{
    private readonly ILiveStreamService _liveStreamService;
    private readonly ICompanyService _companyService;
    private readonly IMapper _mapper;
    private readonly IFileUpladService _fileUpladService;
    private readonly ICompanyScheduleService _scheduleService;
    private readonly ISender _sender;

    public CreateLiveStreamCommandHandler(
        ILiveStreamService liveStreamService,
        ICompanyService companyService,
        IMapper mapper,
        IFileUpladService fileUpladService,
        ICompanyScheduleService scheduleService,
        ISender sender)
    {
        _liveStreamService = liveStreamService;
        _companyService = companyService;
        _mapper = mapper;
        _fileUpladService = fileUpladService;
        _scheduleService = scheduleService;
        _sender = sender;
    }

    public async Task<Result> Handle(
        CreateLiveStreamCommand request, 
        CancellationToken cancellationToken)
    {
        //check is null model
        if(request.addModel is null) return 
        Result.Failure(RadioErrors.ModelIsNUll(nameof(request.addModel)));

        //Get companyId
        var companyId = await _companyService.FindBaseId(request.addModel.RadioId);
        if (companyId <= 0) return Result.Failure(RadioErrors.ModelIsNUll(nameof(companyId)));

        //check in conductor
        var checkModel = new CheckDateViewModel
        {
            CompanyId=companyId,
            RequestBrodcastDate = request.addModel.RealaseDate,
            StartTimeRequest = request.addModel.StartTime,
            EndTimeRequest = request.addModel.EndTime
        };
        var checkTimeIsDb = await _sender.Send(new CheckTimeSlotQuery(checkModel));
        if(checkTimeIsDb.IsSuccess && !checkTimeIsDb.Value) return Result.Failure(RadioErrors.ConfilctSchedule);
        

        var liveStream=_mapper.Map<LiveStream>(request.addModel);
        liveStream.CompanyId = companyId;
        //check is exist poster file
        if(request.addModel.PosterFile.HasFile())
        {
           var resultPoster=await _fileUpladService.FileUpload(request.addModel.PosterFile,"LiveStreams");
           liveStream.PosterFilePath=resultPoster;
        }
        // insert live stream into db
        var resultValue=await _liveStreamService.AddWithReturnAsync(liveStream,cancellationToken);
        
        //check inserted and has tagnames
        if(resultValue!=null && request.addModel.TagNames.Count>0)
        {
            var createTags=new AddLiveStreamTagViewModel
            {
                LiveStreamId=resultValue.Id,
                TagNames=request.addModel.TagNames
            };

          var liveTagResult= await _sender.Send(new LiveStreamTagCommand(createTags));
          if(liveTagResult.IsFailure) return liveTagResult;
        }
        
                //create insert model to schedule 
        var addSchedule = new AddCompanyScheduleViewModel
        {
            AdvertisementId = null,
            IsAdvertisement = false,
            BroadcastDate = request.addModel.RealaseDate,
            Duration = TimeSpan.FromMinutes(request.addModel.Duration),
            StartTime = request.addModel.StartTime,
            EndTime = request.addModel.EndTime,
            LiveStreamId = resultValue!.Id,
            IsLiveStream = true,
            Repeat = false,
            ProgramId = null,
            ProgramEpisodeId = null,
            CompanyId = companyId,
            
                        
        };
        //insert into schedule db 
        var mappedSchedule = _mapper.Map<CompanySchedule>(addSchedule);
        mappedSchedule.IsDeleted = false;
        mappedSchedule.ScheduleStatus = ScheduleStatus.Draft;
        mappedSchedule.PublicId = Guid.NewGuid();
        await _scheduleService.AddAsync(mappedSchedule);
     
        return Result.Success();
    }
}
