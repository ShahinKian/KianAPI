using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.MediaFiles.Services;

public class MediaFileService : EntityRepository<MediaFile>, IMediaFileService
{
    public MediaFileService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }
}
