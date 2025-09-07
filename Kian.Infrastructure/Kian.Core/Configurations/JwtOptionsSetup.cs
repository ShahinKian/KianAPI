using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core.Domain.Dtos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Kian.Core.Configurations;

public class JwtOptionsSetup : 
IConfigureOptions<BearerTokensOptions>
{
    private const string SectionName="Jwt";
    private readonly IConfiguration _configuration;
    public JwtOptionsSetup(IConfiguration configuration)
    {
        _configuration=configuration;
    }

    public void Configure(BearerTokensOptions options)
    {
        _configuration.GetSection(SectionName).Bind(options);
    }
}
