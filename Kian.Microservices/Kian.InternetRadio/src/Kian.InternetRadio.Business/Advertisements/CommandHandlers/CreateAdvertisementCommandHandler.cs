using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MapsterMapper;
using Kian.Core;
using Kian.InternetRadio.Business.Advertisements.Commands;
using Kian.InternetRadio.Business.Advertisements.Services;
using Kian.InternetRadio.Domain.Entities;
using MediatR;

namespace Kian.InternetRadio.Business.Advertisements.CommandHandlers;

public class CreateAdvertisementCommandHandler : IRequestHandler<CreateAdvertisementCommand, Result>
{
    private readonly IAdvertisementService _advertisementService;
    private readonly IMapper _mapper;

    public CreateAdvertisementCommandHandler(IAdvertisementService advertisementService,IMapper mapper)
    {
        _advertisementService = advertisementService;
        _mapper = mapper;
    }

    public async Task<Result> Handle(CreateAdvertisementCommand request, CancellationToken cancellationToken)
    {
        var mappedAdvertisement = _mapper.Map<Advertisement>(request.model);
        await _advertisementService.AddAsync(mappedAdvertisement, cancellationToken);

        return Result.Success();
        
    }
}
