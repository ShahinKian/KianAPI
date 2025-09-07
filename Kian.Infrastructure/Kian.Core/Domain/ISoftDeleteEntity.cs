using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain;
/// <summary>
/// This interface represents entities that have the capability of soft deletion. 
/// Soft deletion means that the record is not actually deleted but its status is changed to indicate that it is no longer active. 
/// This approach is typically used to avoid permanent deletion of data while still maintaining a history of records.
/// </summary>
public interface ISoftDeleteEntity
{
    /// <summary>
    /// Indicates whether the record has been soft-deleted or not.
    /// </summary>
    bool IsDeleted { get; set; }
    /// <summary>
    /// The date and time when the record was first soft-deleted.
    /// </summary>
    DateTimeOffset? DeletedOnUtc { get; set; }
}
