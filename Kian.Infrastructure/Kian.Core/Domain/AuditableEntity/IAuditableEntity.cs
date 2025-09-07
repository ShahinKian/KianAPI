using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain.AuditableEntity;
/// <summary>
/// It's a marker interface,in order to make our entities audit-able.
/// Every entity mark with this interface ,will save audit info to the database.
/// </summary>
public interface IAuditableEntity
{
    
}
