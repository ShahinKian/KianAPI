using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.DataAccess;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Business.Tags.Services;

public class TagService : EntityRepository<Tag>, ITagService
{
    public TagService(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }

    public async Task<Tag> FindByName(string tagName)
    {
        return await _entity.FirstOrDefaultAsync(x=>x.Name==tagName);
    }
}
