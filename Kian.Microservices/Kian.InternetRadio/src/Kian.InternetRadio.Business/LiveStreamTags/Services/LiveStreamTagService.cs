using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.LiveSteamTags.Services;

public class LiveStreamTagService : 
BasicRepository<LiveStreamInTag>, ILiveStreamTagService
{
    public LiveStreamTagService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
