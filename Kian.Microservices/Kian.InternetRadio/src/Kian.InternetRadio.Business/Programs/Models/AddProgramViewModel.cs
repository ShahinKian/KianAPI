using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.Programs.Models;

public class AddProgramViewModel:BaseDto
{
    public Guid RadioId { get; set; }
    public Guid ProgramTypeId { get; set; }
    public string Title { get; set; }
    public IFormFile PosterFile { get; set; }
    public string Description { get; set; }
    public int Duration { get; set; }
    public bool IsMultiSection { get; set; }
    public List<string> TagNames { get; set; }

}
