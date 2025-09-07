using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Business.ProgramInTags.Models;

public class AddProgramTagViewModel
{
    public List<string> TagNames { get; set; }
    public long ProgramId{get;set;}
}
