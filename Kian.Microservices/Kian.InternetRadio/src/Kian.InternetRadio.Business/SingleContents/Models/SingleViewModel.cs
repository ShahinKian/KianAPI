using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.SingleContents.Models;

public class SingleViewModel:BaseDto
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public string UploadDateShamsi { get; set; }
    public string ContentType { get; set; }
    public string MediaType { get; set; }
    public int Duration { get; set; }
    public string Thumbnail { get; set; }
    public bool IsActive { get; set; }
}
