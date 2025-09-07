using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Models;

public class ProgramEpisodeViewModel:BaseDto
{
    public Guid ProgramId { get; set; }
    public string Title { get; set; }
    public string PosterFilePath { get; set; }    
    public string RealaseDate { get; set; }
    public string Duration { get; set; }
    public string StartTime { get; set; }
    public string EndTime { get; set; }
    public bool IsPlayed { get; set; }

}
