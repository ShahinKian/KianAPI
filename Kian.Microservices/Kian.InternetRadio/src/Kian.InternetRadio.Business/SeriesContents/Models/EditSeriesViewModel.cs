using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Http;


namespace Kian.InternetRadio.Business.SeriesContents.Models;

public class EditSeriesViewModel:BaseDto
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public IFormFile CoverImageFile { get; set; }
    public DateTimeOffset UploadDate { get; set; }
    public MediaType MediaType { get; set; }
    public bool IsActive { get; set; }
    public Guid VodCenterId { get; set; }
}
