using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Models;

public class AddProgramEpisodeViewModel:BaseDto
{
    public Guid ProgramId { get; set; }
    public string Title { get; set; }
    public IFormFile PosterFile { get; set; }
    public IFormFile EpisodeFile { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public DateOnly RealaseDate { get; set; }
    public int Duration { get; set; }
}
