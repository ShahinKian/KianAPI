using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.LiveStreams.Services;

public class LiveStreamService : EntityRepository<LiveStream>, ILiveStreamService
{
    public LiveStreamService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
