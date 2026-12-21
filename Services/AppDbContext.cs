using AutomatedRequestTriage.Models;
using Microsoft.EntityFrameworkCore;

namespace AutomatedRequestTriage.Services;

public sealed class TicketEntity
{
    public int Id { get; set; }
    public string RequesterName { get; set; } = "";
    public string RequesterEmail { get; set; } = "";
    public string Description { get; set; } = "";
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public Category Category { get; set; }
    public Priority Priority { get; set; }
    public SupportTeam Team { get; set; }
    public string Explanation { get; set; } = "";
    public TicketStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewedBy { get; set; }

    public Ticket ToTicket() => new(Id, new SupportRequest(RequesterName, RequesterEmail, Description),
        new TriageResult(Title, Summary, Category, Priority, Team, Explanation), Status, AsUtc(CreatedAtUtc),
        ReviewedAtUtc is { } reviewed ? AsUtc(reviewed) : null, ReviewedBy);

    public static TicketEntity From(SupportRequest request, TriageResult draft, DateTime createdUtc) => new()
    {
        RequesterName = request.RequesterName, RequesterEmail = request.RequesterEmail, Description = request.Description,
        Title = draft.Title, Summary = draft.Summary, Category = draft.Category, Priority = draft.Priority, Team = draft.Team,
        Explanation = draft.Explanation, Status = TicketStatus.PendingReview, CreatedAtUtc = createdUtc
    };

    // SQLite returns DateTime with Unspecified kind; values are always stored as UTC.
    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}

public sealed class UserEntity
{
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public UserRole Role { get; set; }
    public SupportTeam? Team { get; set; }
    public string PasswordHash { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }

    public AppUser ToUser() => new(Email, Name, Role, Team, PasswordHash);

    public static UserEntity From(AppUser user) => new()
    {
        Email = user.Email, Name = user.Name, Role = user.Role, Team = user.Team, PasswordHash = user.PasswordHash, CreatedAtUtc = DateTime.UtcNow
    };
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<TicketEntity> Tickets => Set<TicketEntity>();
    public DbSet<UserEntity> Users => Set<UserEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TicketEntity>(ticket =>
        {
            ticket.ToTable("Tickets");
            ticket.Property(t => t.Category).HasConversion<string>();
            ticket.Property(t => t.Priority).HasConversion<string>();
            ticket.Property(t => t.Team).HasConversion<string>();
            ticket.Property(t => t.Status).HasConversion<string>();
            ticket.HasIndex(t => new { t.Team, t.Status });
            ticket.HasIndex(t => t.RequesterEmail);
        });
        modelBuilder.Entity<UserEntity>(user =>
        {
            user.ToTable("Users");
            user.HasKey(u => u.Email);
            // Emails are unique regardless of case.
            user.Property(u => u.Email).UseCollation("NOCASE");
            user.Property(u => u.Role).HasConversion<string>();
            user.Property(u => u.Team).HasConversion<string>();
        });
    }
}

public static class DbSetup
{
    // Creates the SQLite file and tables on first run. Schema changes later need EF migrations.
    public static void Prepare(IDbContextFactory<AppDbContext> factory, string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        using var db = factory.CreateDbContext();
        db.Database.EnsureCreated();
        // The file holds password hashes.
        if (!OperatingSystem.IsWindows() && File.Exists(databasePath))
            File.SetUnixFileMode(databasePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
