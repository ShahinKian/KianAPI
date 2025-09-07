using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;
using Kian.InternetRadio.Domain.Entities;

namespace Kian.InternetRadio.Business;

public static class RadioErrors
{
    public static Error ConfilctRadio(string key)
      => Error.Conflict($"{nameof(RadioErrors)}.{nameof(ConfilctRadio)}", $"این رادیو ' {key} ' قبلا ثبت شده است");
    public static readonly Error ConfilctSchedule
      = Error.Conflict($"{nameof(RadioErrors)}.{nameof(ConfilctSchedule)}", "در این بازه زمانی قبلا برنامه ای ثبت شده است");

    public static readonly Error CreateRadio =
     Error.Validation($"{nameof(RadioErrors)}.{nameof(CreateRadio)}", "Inserted Radio Failed");

    public static Error FindRadio(object id) =>
    Error.NotFound($"{nameof(RadioErrors)}.{nameof(FindRadio)}", $"The radio with Id '{id}' not found");

    public static Error ModelIsNUll(object model) =>
    Error.NotFound($"{nameof(RadioErrors)}.{nameof(ModelIsNUll)}", $"The model name '{model}' is null value");

    public static Error FindProgramType(object id) =>
    Error.NotFound($"{nameof(RadioErrors)}.{nameof(FindProgramType)}", $"The program type with id '{id}' not found");

    public static Error ConfilctProgramType(string key)
  => Error.Conflict($"{nameof(RadioErrors)}.{nameof(ConfilctProgramType)}", $"The program type name '{key}' was registered");

    public static Error ConfilctProgram(string key, long id)
      => Error.Conflict($"{nameof(RadioErrors)}.{nameof(ConfilctProgram)}", $"The program name '{key}' in radio with key '{id}' was registered");

    public static readonly Error CreateProgram =
      Error.Validation($"{nameof(RadioErrors)}.{nameof(CreateProgram)}", "Inserted Programs Failed");
    public static readonly Error CreateEpisodeFile =
      Error.Validation($"{nameof(RadioErrors)}.{nameof(CreateEpisodeFile)}", "Inserted Program Episode File Failed");
    public static Error FindProgram(object id) =>
    Error.NotFound($"{nameof(RadioErrors)}.{nameof(FindProgram)}", $"The program with id '{id}' not found");

    public static Error FindProgramEpisode(object id) =>
    Error.NotFound($"{nameof(RadioErrors)}.{nameof(FindProgramEpisode)}", $"The program episode with Id '{id}' not found");

    public static Error FindLiveStream(object id) =>
    Error.NotFound($"{nameof(RadioErrors)}.{nameof(FindLiveStream)}", $"The live stream with Id '{id}' not found");


    
}
