using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Task5.Data;

namespace Task5.Pages.Users;

public class IndexModel : PageModel
{
    private readonly AppDbContext _db;

    public IndexModel(AppDbContext db)
    {
        _db = db;
    }

    public IReadOnlyList<User> Users { get; private set; } = Array.Empty<User>();
    public long CurrentUserId { get; private set; }

    [TempData] public string? StatusMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        CurrentUserId = long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        // Newest activity first.
        Users = await _db.Users.AsNoTracking()
            .OrderByDescending(u => u.LastSeenAt ?? u.LastLoginAt ?? u.CreatedAt)
            .ThenByDescending(u => u.Id)
            .ToListAsync();
        return Page();
    }

    public Task<IActionResult> OnPostBlockAsync([FromForm(Name = "selectedIds")] long[] selectedIds)
        => RunBulkActionAsync(selectedIds, "block");

    public Task<IActionResult> OnPostUnblockAsync([FromForm(Name = "selectedIds")] long[] selectedIds)
        => RunBulkActionAsync(selectedIds, "unblock");

    public Task<IActionResult> OnPostDeleteAsync([FromForm(Name = "selectedIds")] long[] selectedIds)
        => RunBulkActionAsync(selectedIds, "delete");

    public Task<IActionResult> OnPostDeleteUnverifiedAsync([FromForm(Name = "selectedIds")] long[] selectedIds)
        => RunBulkActionAsync(selectedIds, "delete-unverified");

    public string RelativeTime(User user)
    {
        var when = user.LastSeenAt ?? user.LastLoginAt;
        if (when is null)
            return "Never";

        var span = DateTimeOffset.UtcNow - when.Value;
        if (span.TotalSeconds < 60)
            return "less than a minute ago";
        if (span.TotalMinutes < 60)
        {
            var minutes = (int)span.TotalMinutes;
            return $"{minutes} minute{(minutes == 1 ? "" : "s")} ago";
        }
        if (span.TotalHours < 24)
        {
            var hours = (int)span.TotalHours;
            return $"{hours} hour{(hours == 1 ? "" : "s")} ago";
        }
        if (span.TotalDays < 30)
        {
            var days = (int)span.TotalDays;
            return $"{days} day{(days == 1 ? "" : "s")} ago";
        }
        return when.Value.ToString("MMM d, yyyy");
    }

    public string ExactTime(User user)
    {
        var when = user.LastSeenAt ?? user.LastLoginAt;
        return when is null
            ? "This user has not signed in yet"
            : when.Value.ToUniversalTime().ToString("MMMM d, yyyy HH:mm:ss 'UTC'");
    }

    private async Task<IActionResult> RunBulkActionAsync(long[] selectedIds, string action)
    {
        var ids = (selectedIds ?? Array.Empty<long>()).Distinct().ToArray();
        if (ids.Length == 0)
        {
            ErrorMessage = "Select at least one user first.";
            return RedirectToPage();
        }

        CurrentUserId = long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var selected = await _db.Users.Where(u => ids.Contains(u.Id)).ToListAsync();
        int affected;
        string message;

        switch (action)
        {
            case "block":
                affected = 0;
                foreach (var user in selected.Where(u => u.Status != UserStatus.Blocked))
                {
                    user.Status = UserStatus.Blocked;
                    affected++;
                }
                message = affected == 0
                    ? "No users were blocked. The selected users are already blocked."
                    : $"Blocked {affected} user{(affected == 1 ? "" : "s")}.";
                break;

            case "unblock":
                affected = 0;
                foreach (var user in selected.Where(u => u.Status == UserStatus.Blocked))
                {
                    user.Status = user.EmailConfirmed ? UserStatus.Active : UserStatus.Unverified;
                    affected++;
                }
                message = affected == 0
                    ? "No users were unblocked. Only blocked users can be unblocked."
                    : $"Unblocked {affected} user{(affected == 1 ? "" : "s")}.";
                break;

            case "delete":
                _db.Users.RemoveRange(selected);
                affected = selected.Count;
                message = $"Deleted {affected} user{(affected == 1 ? "" : "s")}.";
                break;

            case "delete-unverified":
                var unverified = selected.Where(u => u.Status == UserStatus.Unverified).ToList();
                _db.Users.RemoveRange(unverified);
                affected = unverified.Count;
                message = affected == 0
                    ? "No unverified users were deleted."
                    : $"Deleted {affected} unverified user{(affected == 1 ? "" : "s")}.";
                break;

            default:
                return BadRequest();
        }

        await _db.SaveChangesAsync();

        // If the signed-in user blocked or deleted their own account, sign them out.
        var me = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == CurrentUserId);
        if (me is null || me.Status == UserStatus.Blocked)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["WarningMessage"] = me is null
                ? "Your account was deleted, so you have been signed out."
                : "Your account is blocked, so you have been signed out.";
            return RedirectToPage("/Account/Login");
        }

        StatusMessage = message;
        return RedirectToPage();
    }
}
