using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramEpisodeFiles.Mapping;

public class ProgramEpisodeFileProfile : Profile
{
    public ProgramEpisodeFileProfile()
    {
        CreateMap<AddEpisodeFileViewModel, ProgramEpisodeFile>()
        .ForMember(x=>x.ProgramEpisodeId,m=>m.Ignore());
    }

}
