using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.AspNetCore.Http;

namespace Kian.InternetRadio.Business.Companies.Models;

public class EditCompanyViewModel:BaseDto
{
    public string Name { get; set; }
    public string Description { get; set; }
    public string Url { get; set; }
    public IFormFile LogoFile { get; set; }
    public string Logo { get; set; }
    public bool IsDeleted { get; set; }
    
}
