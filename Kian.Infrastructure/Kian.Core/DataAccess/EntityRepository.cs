using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Kian.Core.DataAccess;

public class EntityRepository<T> :
 BasicRepository<T> where T : BaseEntity
{
    public EntityRepository(IUnitOfWork unitOfWork) : base(unitOfWork)
    {
    }

    public async Task<T> GetByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default)
    {
        return await _entity.FirstOrDefaultAsync(e => e.PublicId == publicId, cancellationToken);
    }

    public async Task DeleteWithPubicIdAsync(T entity, CancellationToken cancellationToken = default)
    {
        _entity.Remove(entity);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<long> FindBaseId(Guid publicId)
    {
        var entity = await _entity.FirstOrDefaultAsync(x => x.PublicId == publicId);
        if (entity is null) return 0;

        return entity.Id;
    }

    public async Task DeleteByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default)
    {
        var entity = await GetByPublicIdAsync(publicId, cancellationToken);
        if (entity != null)
        {
            _entity.Remove(entity);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

}
