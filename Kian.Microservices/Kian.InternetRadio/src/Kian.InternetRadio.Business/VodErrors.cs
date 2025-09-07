using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;

namespace Kian.InternetRadio.Business;

public static class VodErrors
{
    public static Error FindSingleContent(object id) =>
    Error.NotFound($"{nameof(VodErrors)}.{nameof(FindSingleContent)}", $"The single content with Id: '{id}' not found");

    public static Error FindSeriesContent(object id) =>
    Error.NotFound($"{nameof(VodErrors)}.{nameof(FindSeriesContent)}", $"The series content with Id: '{id}' not found");

    public static Error FindMediaFile(object id) =>
    Error.NotFound($"{nameof(VodErrors)}.{nameof(FindMediaFile)}", $"The media file with Id: '{id}' not found");
    public static Error FindEpisode(object id) =>
    Error.NotFound($"{nameof(VodErrors)}.{nameof(FindEpisode)}", $"The find episode with Id: '{id}' not found");
    
    public static Error FindSeason(object id) =>
    Error.NotFound($"{nameof(VodErrors)}.{nameof(FindSeason)}", $"The find season with Id: '{id}' not found");

}
