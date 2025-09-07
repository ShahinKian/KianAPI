using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.LiveStreams.Models;

public class EditLiveStreamViewModel:BaseDto
{

    public Guid RadioId { get; set; }
    public string Title { get; set; }
    public string LiveUrl { get; set; }
    public string PosterFilePath { get; set; }
    public DateOnly RealaseDate{get;set;}
    public int Duration { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public List<string> TagNames { get; set; }
    public IFormFile PosterFile { get; set; }

}
