namespace Task5.Data;

public enum UserStatus
{
    Unverified = 0,
    Active = 1,
    Blocked = 2,
}

public class User
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public UserStatus Status { get; set; } = UserStatus.Unverified;
    public bool EmailConfirmed { get; set; }
    public string? VerificationToken { get; set; }
    public DateTimeOffset? VerificationTokenExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }

    public string StatusText => Status switch
    {
        UserStatus.Active => "Active",
        UserStatus.Blocked => "Blocked",
        _ => "Unverified",
    };
}
