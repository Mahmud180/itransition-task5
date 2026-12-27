using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Task5.Data;

namespace Task5.Pages.Account;

public class ConfirmEmailModel : PageModel
{
    private readonly AppDbContext _db;

    public ConfirmEmailModel(AppDbContext db)
    {
        _db = db;
    }

    public bool Success { get; private set; }
    public string Message { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync(string? token)
    {
        var now = DateTimeOffset.UtcNow;
        var user = string.IsNullOrWhiteSpace(token)
            ? null
            : await _db.Users.FirstOrDefaultAsync(u => u.VerificationToken == token);

        if (user is null || user.VerificationTokenExpiresAt is null || user.VerificationTokenExpiresAt < now)
        {
            Message = "This confirmation link is invalid or has expired.";
            return Page();
        }

        user.EmailConfirmed = true;
        user.VerificationToken = null;
        user.VerificationTokenExpiresAt = null;

        if (user.Status == UserStatus.Unverified)
        {
            user.Status = UserStatus.Active;
            Success = true;
            Message = "Your e-mail address is confirmed. You can sign in now.";
        }
        else if (user.Status == UserStatus.Blocked)
        {
            Message = "Your e-mail address is confirmed, but your account is blocked. It stays blocked until an administrator unblocks it.";
        }
        else
        {
            Success = true;
            Message = "Your e-mail address is already confirmed. You can sign in.";
        }

        await _db.SaveChangesAsync();
        return Page();
    }
}
