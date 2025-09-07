using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Domain.Entities;

public class ProgramInTag
{
    public long ProgramId { get; set; }
    public virtual Program Program{get;set;}

    public long TagId{get;set;}
    public virtual Tag Tag{get;set;}
}
