using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain;
/// <summary>
/// This is an abstract base class for all domain entities. It provides common properties 
/// such as unique identifiers and timestamp information which are shared across all entities.
/// Derived classes must inherit from this class to automatically include these common fields and 
/// can also add additional properties specific to the individual entity. This helps in ensuring consistency 
/// and reducing code duplication throughout the application.
/// </summary>
public abstract class BaseEntity
{
    /// <summary>
    /// Gets or sets the unique identifier for the entity.
    /// </summary>
    public long Id { get; set; }
    /// <summary>
    /// A public identifier used for API exposure and to enhance security by hiding internal database keys.
    /// </summary>
    public Guid PublicId { get; set; }

}
