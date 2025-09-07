using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.Episodes.Models;

public class EpisodeViewModel:BaseDto
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string FilePath { get; set; }
    public int Duration { get; set; }
    public string Thumbnail { get; set; }
    public int Order { get; set; }
    public Guid? SeasonId { get; set; }
    public string SeasonName { get; set; }
    public bool IsActive { get; set; }
}
