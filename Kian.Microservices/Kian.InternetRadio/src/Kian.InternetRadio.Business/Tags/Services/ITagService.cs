using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Tags.Services;

public interface ITagService:IEntityRepository<Tag>
{
    Task<Tag> FindByName(string tagName);
}
