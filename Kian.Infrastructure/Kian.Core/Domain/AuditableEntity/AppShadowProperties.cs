using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain.AuditableEntity;
/// <summary>
/// Represent Shadow Properties
/// </summary>
public class AppShadowProperties
{
    public string UserAgent { get; set; }
    public string UserIp { get; set; }
    public DateTime Now { get; set; }
    public int? UserId { get; set; }
}
