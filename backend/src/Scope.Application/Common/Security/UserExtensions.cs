using System.Globalization;
using System.Security.Claims;

namespace Scope.Application.Common.Security;

public static class UserExtensions
{
    public static int UserId(this ClaimsPrincipal p) => int.Parse(p.FindFirst(ClaimTypes.NameIdentifier)!.Value, CultureInfo.InvariantCulture);
}
