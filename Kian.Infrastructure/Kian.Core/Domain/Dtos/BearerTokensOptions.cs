#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Kian.Core.Domain.Dtos;

public class BearerTokensOptions
{
    public required string SigningPrivateKeyPath { set; get; }
    public string? PreviousPublicKeyDirectory { set; get; }
    public required string Issuer { set; get; }
    public required string Audience { set; get; }
    public int AccessTokenExpirationMinutes { set; get; }
    public int RefreshTokenExpirationMinutes { set; get; }
    public bool AllowMultipleLoginsFromTheSameUser { set; get; }
    public bool AllowSignoutAllUserActiveClients { set; get; }
}
