using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kian.Core;

namespace Kian.Authorization.Business;

public static class AuthError
{
    public static readonly Error Login =
     Error.Unauthorized($"{nameof(AuthError)}.{nameof(Login)}", "نام کاربری یا کلمه عبور اشتباه است");
    public static readonly Error NotAccess =
     Error.Unauthorized($"{nameof(AuthError)}.{nameof(NotAccess)}", "شما به این سیستم دسترسی ندارید .");
    public static Error NullModel(string description) =>
     Error.Validation($"{nameof(AuthError)}.{nameof(NullModel)}",description);
}
