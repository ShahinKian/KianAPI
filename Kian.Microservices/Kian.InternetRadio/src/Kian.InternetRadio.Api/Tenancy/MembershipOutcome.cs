using Kian.InternetRadio.DataAccess.Context;
using Kian.InternetRadio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kian.InternetRadio.Api.Tenancy;

public enum MembershipOutcome { Applied, NotFound, LastOwner }
