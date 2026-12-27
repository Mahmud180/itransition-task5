using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Task5.Data;

namespace Task5.Pages.Account;

public class LoginModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _passwords;

    public LoginModel(AppDbContext db, IPasswordHasher<User> passwords)
    {
        _db = db;
        _passwords = passwords;
    }

    [BindProperty]
    [Required(ErrorMessage = "Enter your e-mail address.")]
    [EmailAddress(ErrorMessage = "Enter a valid e-mail address.")]
    public string Email { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter your password.")]
    public string Password { get; set; } = "";

    [BindProperty]
    public bool RememberMe { get; set; }

    [TempData] public string? InfoMessage { get; set; }
    [TempData] public string? WarningMessage { get; set; }

    public IActionResult OnGet(string? reason, string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Users/Index");

        if (!string.IsNullOrEmpty(WarningMessage))
            return Page();

        WarningMessage = reason switch
        {
            "blocked" => "Your account is blocked, so you have been signed out.",
            "deleted" => "Your account no longer exists, so you have been signed out.",
            _ => null,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        if (!ModelState.IsValid)
            return Page();

        var email = Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email);

        var passwordCheck = user is null
            ? PasswordVerificationResult.Failed
            : _passwords.VerifyHashedPassword(user, user.PasswordHash, Password);

        if (user is null || passwordCheck == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(string.Empty, "Invalid e-mail or password.");
            return Page();
        }

        if (user.Status == UserStatus.Blocked)
        {
            ModelState.AddModelError(string.Empty, "Your account is blocked. Contact an administrator.");
            return Page();
        }

        var now = DateTimeOffset.UtcNow;
        user.LastLoginAt = now;
        user.LastSeenAt = now;
        await _db.SaveChangesAsync();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Email, user.Email),
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var properties = new AuthenticationProperties
        {
            IsPersistent = RememberMe,
            ExpiresUtc = RememberMe ? now.AddDays(14) : null,
        };
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            properties);

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        return RedirectToPage("/Users/Index");
    }
}
