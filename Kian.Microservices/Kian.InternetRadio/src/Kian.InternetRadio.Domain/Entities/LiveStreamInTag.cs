using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.InternetRadio.Domain.Entities;

public class LiveStreamInTag
{
    public long LiveStreamId{get;set;}
    public virtual LiveStream LiveStream{get;set;}
    public long TagId{get;set;}
    public virtual Tag Tag{get;set;}


}
