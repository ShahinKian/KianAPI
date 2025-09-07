using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Kian.Core.DataAccess;

public class BasicRepository<T>:IBasicRepository<T> where T :class
{
     protected readonly IUnitOfWork _unitOfWork;
    protected readonly DbSet<T> _entity;

    public BasicRepository(IUnitOfWork unitOfWork)
    {
        _unitOfWork=unitOfWork;
        _entity=_unitOfWork.Set<T>();
    }
    public async Task AddAsync(T entity,CancellationToken cancellationToken=default)
    {                 
        await _entity.AddAsync(entity,cancellationToken);
    }

    public async Task AddRangeAsync(List<T> entities, CancellationToken cancellationToken = default)
    {
        await _entity.AddRangeAsync(entities,cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<T> AddWithReturnAsync(T entity, CancellationToken cancellationToken = default)
    {
        await _entity.AddAsync(entity,cancellationToken);
        await _unitOfWork.SaveChangesAsync();
        return entity;
    }

    public void DeleteAll(List<T> entities)
    {
        if(entities.Count>0)
        {
           _entity.RemoveRange(entities);
        }
        _unitOfWork.SaveChanges();
    }

    public async Task DeleteAsync(long id,CancellationToken cancellationToken=default)
    {
        var findEntity=await _entity.FindAsync(id,cancellationToken);
        if(findEntity!=null)
        {
            _entity.Remove(findEntity);
        }
    }




    public async Task<IEnumerable<T>> GetAllAsync(CancellationToken cancellationToken=default)
    {
        return await _entity.AsNoTracking().ToListAsync(cancellationToken);
    }

    public IQueryable<T> GetAllQueryable(CancellationToken cancellationToken = default)
    {
        return _entity.AsNoTracking().AsQueryable();
    }

    public async Task<T> GetByIdAsync(long id,CancellationToken cancellationToken=default)
    {
        return await _entity.FindAsync(id,cancellationToken);
    }


    public IQueryable<T> Query()
    {
        return _entity.AsNoTracking();
    }

    public void Update(T entity)
    {
         _unitOfWork.MarkAsChanged(entity);
    }

    public void Update(T entity, CancellationToken cancellationToken = default)
    {
        _unitOfWork.MarkAsChanged(entity);
    }

    public async Task UpdateAndSaveAsync(T entity,CancellationToken cancellationToken=default)
    {
        _entity.Update(entity);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
