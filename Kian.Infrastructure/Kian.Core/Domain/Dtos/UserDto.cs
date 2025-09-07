using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain.Dtos;

public class UserDto
{
    public long? Id { get; set; }
    public string UserName { get; set; }
    public string DisplayName{get;set;}
    public string SerialNumber{get;set;}
    public string UserPhoto{get;set;}
}
