using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.AspNetCore.Http;


namespace Kian.InternetRadio.Business.Episodes.Models;

public class EditEpisodeViewModel:BaseDto
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImagePath { get; set; }
    public IFormFile CoverImageFile { get; set; }
    public int Duration { get; set; }
    public string Thumbnail { get; set; }
    public int Order { get; set; }
    public Guid? SeasonId { get; set; }
    public bool IsActive { get; set; }
}
