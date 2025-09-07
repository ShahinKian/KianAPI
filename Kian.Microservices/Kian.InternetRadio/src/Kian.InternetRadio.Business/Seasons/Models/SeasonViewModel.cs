using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;

namespace Kian.InternetRadio.Business.Seasons.Models;

public class SeasonViewModel:BaseDto
{
    public int Number { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string CoverImage { get; set; }
    public bool IsActive { get; set; }
    public Guid SeriesContentId { get; set; }
    public string SeriesContentName { get; set; }
}
