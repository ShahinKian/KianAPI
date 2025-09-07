using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.Tags.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.Tags.Mapping;

public class TagProfile:Profile
{
    public TagProfile()
    {
      CreateMap<AddTagViewModel,Tag>();         
    }
}
