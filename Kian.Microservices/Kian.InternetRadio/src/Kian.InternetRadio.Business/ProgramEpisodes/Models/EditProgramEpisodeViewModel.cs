using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.ProgramEpisodes.Models;

public class EditProgramEpisodeViewModel:BaseDto
{

    public Guid ProgramId { get; set; }
    public string Title { get; set; }
    public IFormFile PosterFile { get; set; }
    public string PosterFilePath { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public DateOnly RealaseDate { get; set; }
    public int Duration { get; set; }
}
