using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.LiveStreams.Models;

public class LiveStreamViewModel:BaseDto
{
    public Guid RadioId{ get; set; }
    public string RadioName { get; set; }
    public string Title { get; set; }
    public string LiveUrl { get; set; }
    public string PosterFilePath { get; set; }
    public string RealaseDate { get; set; }
    public string Duration { get; set; }
    public string StartTime { get; set; }
    public string EndTime { get; set; }

}
