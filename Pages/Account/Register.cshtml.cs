using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Task5.Data;
using Task5.Services;

namespace Task5.Pages.Account;

public class RegisterModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<User> _passwords;
    private readonly EmailQueue _emailQueue;

    public RegisterModel(AppDbContext db, IPasswordHasher<User> passwords, EmailQueue emailQueue)
    {
        _db = db;
        _passwords = passwords;
        _emailQueue = emailQueue;
    }

    [BindProperty]
    [Required(ErrorMessage = "Enter your name.")]
    [StringLength(100, ErrorMessage = "Name can be at most 100 characters.")]
    public string Name { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter your e-mail address.")]
    [EmailAddress(ErrorMessage = "Enter a valid e-mail address.")]
    [StringLength(254, ErrorMessage = "E-mail can be at most 254 characters.")]
    public string Email { get; set; } = "";

    [BindProperty]
    [Required(ErrorMessage = "Enter a password.")]
    [StringLength(128, ErrorMessage = "Password can be at most 128 characters.")]
    public string Password { get; set; } = "";

    public string? InfoMessage { get; private set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToPage("/Users/Index");

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        var name = Name.Trim();
        if (name.Length == 0)
        {
            ModelState.AddModelError(nameof(Name), "Enter your name.");
            return Page();
        }

        var email = Email.Trim().ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

        var user = new User
        {
            Name = name,
            Email = email,
            Status = UserStatus.Unverified,
            EmailConfirmed = false,
            VerificationToken = token,
            VerificationTokenExpiresAt = now.AddHours(24),
            CreatedAt = now,
        };
        user.PasswordHash = _passwords.HashPassword(user, Password);

        try
        {
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The unique index ux_users_email_lower on lower(email) rejected the duplicate.
            // This is an expected outcome, so it is reported as an informational message.
            InfoMessage = "An account with this e-mail already exists. Sign in with this address or use a different e-mail.";
            return Page();
        }

        var confirmUrl = Url.Page(
            "/Account/ConfirmEmail",
            pageHandler: null,
            values: new { token },
            protocol: Request.Scheme,
            host: Request.Host.Value)!;

        var text = $"Hello {name},\r\n\r\n"
            + "Please confirm your e-mail address for the user management app:\r\n\r\n"
            + confirmUrl + "\r\n\r\n"
            + "The link is valid for 24 hours.\r\n";
        var html = $"<p>Hello {WebUtility.HtmlEncode(name)},</p>"
            + "<p>Please confirm your e-mail address for the user management app:</p>"
            + $"<p><a href=\"{WebUtility.HtmlEncode(confirmUrl)}\">Confirm e-mail address</a></p>"
            + "<p>The link is valid for 24 hours.</p>";

        // The message goes to the background queue; registration does not wait for SMTP.
        await _emailQueue.EnqueueAsync(new EmailMessage(user.Email, user.Name, "Confirm your e-mail address", text, html));

        TempData["InfoMessage"] = $"Account created. You can sign in now. We also sent a confirmation link to {user.Email}.";
        return RedirectToPage("/Account/Login");
    }
}
