using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Http;


namespace Kian.InternetRadio.Business.Seasons.Models;

public class EditSeasonViewModel:BaseDto
{
     public int Number { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public IFormFile CoverImageFile { get; set; }
    public bool IsActive { get; set; }
    public Guid SeriesContentId { get; set; }
}
