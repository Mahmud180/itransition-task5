using Microsoft.EntityFrameworkCore;

namespace Task5.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var user = modelBuilder.Entity<User>();
        user.ToTable("users");
        user.HasKey(u => u.Id);

        user.Property(u => u.Id).HasColumnName("id");
        user.Property(u => u.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        user.Property(u => u.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        user.Property(u => u.PasswordHash).HasColumnName("password_hash").IsRequired();
        user.Property(u => u.Status).HasColumnName("status").HasConversion<int>().IsRequired();
        user.Property(u => u.EmailConfirmed).HasColumnName("email_confirmed").HasDefaultValue(false).IsRequired();
        user.Property(u => u.VerificationToken).HasColumnName("verification_token").HasMaxLength(128);
        user.Property(u => u.VerificationTokenExpiresAt).HasColumnName("verification_token_expires_at");
        user.Property(u => u.CreatedAt).HasColumnName("created_at").IsRequired();
        user.Property(u => u.LastLoginAt).HasColumnName("last_login_at");
        user.Property(u => u.LastSeenAt).HasColumnName("last_seen_at");

        // The unique e-mail index is added with raw SQL in the InitialCreate migration.
        user.HasIndex(u => u.VerificationToken).HasDatabaseName("ix_users_verification_token");
    }
}
