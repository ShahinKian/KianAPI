using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.VodCenters.Models;

public class AddVodCenterViewModel : BaseDto
{
    public string Name { get; set; }
    public string Description { get; set; }
    public VodType VodType { get; set; }
    public Guid CompanyId { get; set; }
    public bool IsActive { get; set; }

}
