using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Task5.Data;

namespace Task5.Middleware;

// Runs before every request that is not marked [AllowAnonymous]. When the request
// carries a sign-in cookie, the user must still exist in the database and must not be
// blocked. Otherwise the cookie is removed and the browser is redirected to the login page.
public class ActiveUserMiddleware
{
    private readonly RequestDelegate _next;

    public ActiveUserMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        var endpoint = context.GetEndpoint();
        var isAnonymous = endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is not null;

        if (!isAnonymous && context.User.Identity?.IsAuthenticated == true)
        {
            var idText = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!long.TryParse(idText, out var userId))
            {
                await SignOutAndRedirectAsync(context, "deleted");
                return;
            }

            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null || user.Status == UserStatus.Blocked)
            {
                var reason = user is null ? "deleted" : "blocked";
                await SignOutAndRedirectAsync(context, reason);
                return;
            }

            var now = DateTimeOffset.UtcNow;
            if (user.LastSeenAt is null || now - user.LastSeenAt.Value > TimeSpan.FromSeconds(60))
            {
                await db.Users.Where(u => u.Id == userId)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.LastSeenAt, now));
            }
        }

        await _next(context);
    }

    private static async Task SignOutAndRedirectAsync(HttpContext context, string reason)
    {
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        context.Response.Redirect($"/Account/Login?reason={reason}");
    }
}
