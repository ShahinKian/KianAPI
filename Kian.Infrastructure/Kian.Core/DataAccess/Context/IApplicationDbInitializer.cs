using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.DataAccess.Context;

public interface IApplicationDbInitializer
{
    /// <summary>
    /// Applies any pending migrations for the context to the database.
    /// Will create the database if it does not already exist.
    /// </summary>
    void Initialize();
    /// <summary>
    /// Adds some default values to the Db
    /// </summary>
    void SeedData();

}
