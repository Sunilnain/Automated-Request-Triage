using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutomatedRequestTriage.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AutomatedRequestTriage.Services;

public sealed class AuthOptions
{
    public string DemoPassword { get; set; } = "";
    // Required to sign up as a team admin; admin sign-up is disabled while empty.
    public string AdminSignupCode { get; set; } = "";
    // Old JSON accounts file; imported into the database once if the Users table is empty.
    public string UsersFile { get; set; } = "";
    public List<UserSeed> Users { get; set; } = [];
}

public sealed class UserSeed
{
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public UserRole Role { get; set; }
    public SupportTeam? Team { get; set; }
}

// Seed accounts come from configuration and share Auth:DemoPassword; signed-up accounts live in the Users table
// and are cached in memory at startup. Replace with a real identity provider for production.
public sealed class UserStore
{
    private static readonly JsonSerializerOptions FileJson = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly object gate = new();
    private readonly PasswordHasher<AppUser> hasher = new();
    private readonly Dictionary<string, AppUser> users = new(StringComparer.OrdinalIgnoreCase);
    private readonly AppUser decoy = new("", "", UserRole.Employee, null, "");
    private readonly string decoyHash;
    private readonly string adminSignupCode;
    private readonly string legacyFile;
    private readonly IDbContextFactory<AppDbContext> dbFactory;
    private readonly ILogger<UserStore> logger;

    public UserStore(IOptions<AuthOptions> options, IDbContextFactory<AppDbContext> dbFactory, ILogger<UserStore> logger)
    {
        var settings = options.Value;
        this.dbFactory = dbFactory;
        this.logger = logger;
        adminSignupCode = settings.AdminSignupCode ?? "";
        legacyFile = settings.UsersFile ?? "";
        decoyHash = hasher.HashPassword(decoy, Guid.NewGuid().ToString("N"));
        if (string.IsNullOrEmpty(settings.DemoPassword))
        {
            logger.LogWarning("Auth:DemoPassword is not configured; seed accounts cannot sign in.");
        }
        else
        {
            foreach (var seed in settings.Users)
            {
                if (seed.Role == UserRole.TeamAdmin && seed.Team is null)
                    throw new InvalidOperationException($"Admin {seed.Email} needs a Team.");
                var user = new AppUser(seed.Email.Trim(), seed.Name.Trim(), seed.Role, seed.Role == UserRole.TeamAdmin ? seed.Team : null, "");
                users[user.Email] = user with { PasswordHash = hasher.HashPassword(user, settings.DemoPassword) };
            }
        }
        LoadRegistered();
    }

    public IReadOnlyList<AppUser> All
    {
        get { lock (gate) return users.Values.OrderBy(user => user.Role).ThenBy(user => user.Team).ThenBy(user => user.Name).ToArray(); }
    }

    public bool AdminSignupEnabled => adminSignupCode.Length > 0;

    public bool AdminCodeMatches(string? code) =>
        AdminSignupEnabled && code is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(adminSignupCode));

    // A team makes the account a TeamAdmin for that team; the caller must check AdminCodeMatches first. Returns null if the email is taken.
    public AppUser? Register(string name, string email, string password, SupportTeam? team = null)
    {
        var user = new AppUser(email.Trim(), name.Trim(), team is null ? UserRole.Employee : UserRole.TeamAdmin, team, "");
        user = user with { PasswordHash = hasher.HashPassword(user, password) };
        lock (gate)
        {
            if (users.ContainsKey(user.Email)) return null;
            using var db = dbFactory.CreateDbContext();
            db.Users.Add(UserEntity.From(user));
            try { db.SaveChanges(); }
            catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteErrorCode: 19 }) { return null; }
            users[user.Email] = user;
            return user;
        }
    }

    public AppUser? Validate(string email, string password)
    {
        AppUser? user;
        lock (gate) users.TryGetValue(email.Trim(), out user);
        if (user is null)
        {
            // Verify against a decoy so unknown emails take the same time as wrong passwords.
            hasher.VerifyHashedPassword(decoy, decoyHash, password);
            return null;
        }
        return hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed ? user : null;
    }

    private void LoadRegistered()
    {
        using var db = dbFactory.CreateDbContext();
        if (!db.Users.Any()) ImportLegacyFile(db);
        foreach (var row in db.Users.AsNoTracking().ToList())
        {
            // Configured seed accounts win over a stored account with the same email.
            if (IsValid(row.ToUser())) users.TryAdd(row.Email, row.ToUser());
        }
    }

    private void ImportLegacyFile(AppDbContext db)
    {
        if (legacyFile.Length == 0 || !File.Exists(legacyFile)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<List<AppUser>>(File.ReadAllText(legacyFile), FileJson) ?? [];
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var user in saved.Where(user => IsValid(user) && seen.Add(user.Email))) db.Users.Add(UserEntity.From(user));
            db.SaveChanges();
            File.Move(legacyFile, legacyFile + ".migrated", overwrite: true);
            logger.LogInformation("Imported {Count} accounts from {File} into the database.", seen.Count, legacyFile);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or DbUpdateException)
        {
            logger.LogError(ex, "Could not import accounts from {File}.", legacyFile);
        }
    }

    private static bool IsValid(AppUser user) =>
        !string.IsNullOrWhiteSpace(user.Email) && !string.IsNullOrEmpty(user.PasswordHash) && Enum.IsDefined(user.Role)
        && (user.Role == UserRole.TeamAdmin ? user.Team is { } team && Enum.IsDefined(team) : user.Team is null);
}
