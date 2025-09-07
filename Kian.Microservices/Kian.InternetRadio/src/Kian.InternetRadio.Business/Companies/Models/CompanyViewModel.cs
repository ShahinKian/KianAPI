using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.Companies.Models;

public class CompanyViewModel:BaseDto
{
    public string Name { get; set; }
    public string Description { get; set; }
    public string Url { get; set; }
    public string Logo { get; set; }
    public bool IsDeleted { get; set; }
    public string DeletedOnUtc { get; set; }
}
