using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain.Dtos;

public abstract class BaseDto
{
   public Guid PublicId{ get; set; }
}
