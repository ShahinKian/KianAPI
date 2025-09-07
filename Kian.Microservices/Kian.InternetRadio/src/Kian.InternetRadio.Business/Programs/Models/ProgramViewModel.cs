using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.Programs.Models;

public class ProgramViewModel:BaseDto
{

    public Guid RadioId { get; set; }
    public string RadioName { get; set; }
    public Guid ProgramTypeId { get; set; }
    public string ProgramTypeName { get; set; }
    public string Title { get; set; }
    public string PosterFilePath { get; set; }
    public string Description { get; set; }
    public double Duration { get; set; }
    public bool IsMultiSection { get; set; }
}
