using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Kian.Core.Domain.Dtos;

public class Token
{
    [JsonPropertyName("refreshToken")]
    [Required]
    public required string RefreshToken { get; set; }
}
