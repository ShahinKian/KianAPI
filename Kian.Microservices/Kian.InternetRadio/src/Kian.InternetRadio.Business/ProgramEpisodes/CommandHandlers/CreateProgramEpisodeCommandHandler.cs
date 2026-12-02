using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.Core.Extentions;
using Kian.Core.Services.Mvc;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Commands;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Models;
using Kian.InternetRadio.Business.ProgramEpisodes.Commands;
using Kian.InternetRadio.Business.ProgramEpisodes.Services;
using Kian.InternetRadio.Business.Programs.Services;
using Kian.InternetRadio.Business.CompanySchedules.Models;
using Kian.InternetRadio.Business.CompanySchedules.Query;
using Kian.InternetRadio.Business.CompanySchedules.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;
using Kian.InternetRadio.Business.Companies.Services;

namespace Kian.InternetRadio.Business.ProgramEpisodes.CommandHandlers;

public record CreateProgramEpisodeCommandHandler :
IRequestHandler<CreateProgramEpisodeCommand, Result>
{
    private readonly IProgramEpisodeService _programEpisodeService;
    private readonly IProgramService _programService;
    private readonly ICompanyScheduleService _scheduleService;
    private readonly IFileUpladService _fileUpladService;
    private readonly IMapper _mapper;
    private readonly ISender _sender;

    public CreateProgramEpisodeCommandHandler(
        IProgramEpisodeService programEpisodeService,
        IProgramService programService,
        ICompanyScheduleService scheduleService,
        IFileUpladService fileUpladService,
        IMapper mapper, ISender sender)
    {
        _programEpisodeService = programEpisodeService;
        _programService = programService;
        _scheduleService = scheduleService;
        _fileUpladService = fileUpladService;
        _mapper = mapper;
        _sender = sender;
    }

    public async Task<Result> Handle(CreateProgramEpisodeCommand request, CancellationToken cancellationToken)
    {
        //check if null model
        if (request.addModel is null)
            return Result.Failure(RadioErrors.ModelIsNUll(nameof(request.addModel)));

        //Get companyId
        var findProgram = await _programService.GetByPublicIdAsync(request.addModel.ProgramId);
        if (findProgram is null) return Result.Failure(RadioErrors.ModelIsNUll(nameof(findProgram)));


        //check in conductor
        var checkModel = new CheckDateViewModel
        {
            CompanyId=findProgram.CompanyId,
            RequestBrodcastDate = request.addModel.RealaseDate,
            StartTimeRequest = request.addModel.StartTime,
            EndTimeRequest = request.addModel.EndTime
        };
        var checkTimeIsDb = await _sender.Send(new CheckTimeSlotQuery(checkModel));
        if(checkTimeIsDb.IsSuccess && !checkTimeIsDb.Value) return Result.Failure(RadioErrors.ConfilctSchedule);
        //mapp model to program episode
        var programEpisode = _mapper.Map<ProgramEpisode>(request.addModel);
        programEpisode.ProgramId = findProgram.Id;
        if (request.addModel.PosterFile.HasFile())
        {
            var resultPosterPath = await _fileUpladService.FileUpload(
             request.addModel.PosterFile,
             "ProgramEpisodes"
            );
            if (!string.IsNullOrEmpty(resultPosterPath))
            {
                programEpisode.PosterFilePath = resultPosterPath;
            }
        }
        var resultValue = await _programEpisodeService.AddWithReturnAsync(programEpisode, cancellationToken);
        if (resultValue != null && request.addModel.EpisodeFile.HasFile())
        {
            var fileModel = new AddEpisodeFileViewModel
            {
                ProgramEpisodeId = resultValue.PublicId,
                EpisodeFile = request.addModel.EpisodeFile,
                FileSize = request.addModel.EpisodeFile.GetFileSize(),
                FileExtention = request.addModel.EpisodeFile.GetFileExtension()
            };
            var resultFile = await _sender.Send(new CreateEpisodFileCommand(fileModel));
            if (resultFile.IsFailure)
            {
                return Result.Failure(RadioErrors.CreateEpisodeFile);
            }          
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
            LiveStreamId = null,
            Repeat = false,
            ProgramId = findProgram.Id,
            ProgramEpisodeId = resultValue.Id,
            CompanyId = findProgram.CompanyId,
            IsLiveStream = false,
                        
        };
        //insert into schedule db 
        var mappedSchedule = _mapper.Map<CompanySchedule>(addSchedule);
        mappedSchedule.PublicId = Guid.NewGuid();
        mappedSchedule.ScheduleStatus = ScheduleStatus.Draft;
        await _scheduleService.AddAsync(mappedSchedule);
     
        return Result.Success();
    }
}
