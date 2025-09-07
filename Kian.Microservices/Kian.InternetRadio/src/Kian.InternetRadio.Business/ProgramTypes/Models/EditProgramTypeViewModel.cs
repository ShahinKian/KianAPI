using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Business.ProgramTypes.Models;

public record EditProgramTypeViewModel
{
    public Guid PublicId { get; set; }
    public string Name { get; set; }
    public bool IsDeleted { get; set; }
    public string DeletedOnUtc { get; set; }
}
