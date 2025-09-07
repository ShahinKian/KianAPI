using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class ProgramEpisodeFile : BaseEntity,ISoftDeleteEntity
{
    public long ProgramEpisodeId { get; set; }
    public virtual ProgramEpisode ProgramEpisode { get; set; }
    public string FilePath { get; set; }
    public string FileSize { get; set; }
    public string FileExtention { get; set; }
    public DateTimeOffset CreatedDateTime{get;set;}
    public DateTimeOffset ModifiedDateTime{get;set;}
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedOnUtc { get; set; }
}
