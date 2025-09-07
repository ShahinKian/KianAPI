using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.Core.DataAccess;

public interface IEntityRepository<T>: IBasicRepository<T> 
where T :BaseEntity
{

    Task DeleteWithPubicIdAsync(T entity, CancellationToken cancellationToken = default);
    Task<T> GetByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default);
    Task<long> FindBaseId(Guid publicId);
    Task DeleteByPublicIdAsync(Guid publicId, CancellationToken cancellationToken = default);
}
