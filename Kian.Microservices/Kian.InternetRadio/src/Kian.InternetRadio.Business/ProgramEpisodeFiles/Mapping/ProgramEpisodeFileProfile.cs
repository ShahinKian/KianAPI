using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mapster;
using Kian.InternetRadio.Business.ProgramEpisodeFiles.Models;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business.ProgramEpisodeFiles.Mapping;

public class ProgramEpisodeFileProfile  : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<AddEpisodeFileViewModel, ProgramEpisodeFile>()
        .Ignore(x=>x.ProgramEpisodeId);
    }

}
