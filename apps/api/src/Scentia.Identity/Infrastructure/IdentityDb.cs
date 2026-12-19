using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Scentia.Identity.Domain;

namespace Scentia.Identity.Infrastructure;

/// <summary>Database context of the Identity module. Owns the <c>identity</c> schema only.</summary>
public sealed class IdentityDb(DbContextOptions<IdentityDb> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public const string Schema = "identity";

    /// <summary>Keys for e-mail and reset tokens must survive restarts and be shared by all instances.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);
        builder.Entity<AuditEvent>(audit =>
        {
            audit.ToTable("audit_events");
            audit.HasKey(e => e.Id);
            audit.Property(e => e.Type).HasMaxLength(64).IsRequired();
            audit.Property(e => e.IpAddress).HasMaxLength(64);
            audit.Property(e => e.UserAgent).HasMaxLength(256);
            audit.Property(e => e.Detail).HasMaxLength(200);
            audit.HasIndex(e => new { e.UserId, e.At });
            audit.HasIndex(e => e.At);
        });
        builder.Entity<RecoveryCode>(code =>
        {
            code.ToTable("recovery_codes");
            code.HasKey(c => c.Id);
            code.Property(c => c.CodeHash).HasMaxLength(64).IsRequired();
            code.HasIndex(c => new { c.UserId, c.CodeHash }).IsUnique();
            code.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Invitation>(invite =>
        {
            invite.ToTable("invitations");
            invite.HasKey(i => i.Id);
            invite.Property(i => i.CodeHash).HasMaxLength(64).IsRequired();
            invite.Property(i => i.Note).HasMaxLength(100);
            invite.HasIndex(i => i.CodeHash).IsUnique();
        });
        builder.Entity<AppUser>(user =>
        {
            user.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            user.Property(u => u.CreatedAt).IsRequired();
            user.Property(u => u.TermsVersion).HasMaxLength(20);
            user.Property(u => u.TotpSecret).HasMaxLength(512);
        });
    }
}
