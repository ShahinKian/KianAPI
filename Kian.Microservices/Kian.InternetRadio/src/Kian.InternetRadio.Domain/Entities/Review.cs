using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;
using Kian.Core.Domain.AuditableEntity;

namespace Kian.InternetRadio.Domain.Entities;

public class Review:BaseEntity,IAuditableEntity
{
    public int RadioId { get; set; }
    public int UserId { get; set; } // one-to-one association
    public int Rating { get; set; }
    public string Comment { get; set; }
    

}
