using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Business.LiveSteamTags.Models;

public class AddLiveStreamTagViewModel
{
    public List<string> TagNames { get; set; }
    public long LiveStreamId{get;set;}
}
