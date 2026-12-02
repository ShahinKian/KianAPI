using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain;

namespace Kian.InternetRadio.Domain.Entities;

public class CompanyUser : BaseEntity
{
    public long CompanyId { get; set; }
    public virtual Company Company { get; set; }
    public long? UserId { get; set; }
    public string TenantRole { get; set; } = "Viewer";
    public string Username { get; set; }
    public DateTimeOffset JoinedAtDate { get; set; }
}
