using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.ProgramEpisodeFiles.Models;

public class AddEpisodeFileViewModel
{
    public Guid ProgramEpisodeId { get; set; }
    public IFormFile EpisodeFile{get;set;}
    public string FileSize { get; set; }
    public string FileExtention { get; set; }
}
