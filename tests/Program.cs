using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutomatedRequestTriage.Models;
using AutomatedRequestTriage.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException($"FAILED: {name}");
    checks++;
    Console.WriteLine($"PASS: {name}");
}

// Each test database is a temp SQLite file, removed when the process exits.
var tempDir = Path.Combine(Path.GetTempPath(), $"triage-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(tempDir);
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    SqliteConnection.ClearAllPools();
    try { Directory.Delete(tempDir, true); } catch (IOException) { }
};
TestDbFactory NewDb()
{
    var factory = new TestDbFactory(Path.Combine(tempDir, $"{Guid.NewGuid():N}.db"));
    using var db = factory.CreateDbContext();
    db.Database.EnsureCreated();
    return factory;
}
UserStore Users(AuthOptions options, IDbContextFactory<AppDbContext>? db = null) =>
    new(Options.Create(options), db ?? NewDb(), NullLogger<UserStore>.Instance);

// Gemini service with a stubbed HTTP handler.
GeminiTriageService Gemini(Func<HttpRequestMessage, HttpResponseMessage> respond, string apiKey = "test-key") =>
    new(new StubFactory(respond), Options.Create(new GeminiOptions { ApiKey = apiKey }), NullLogger<GeminiTriageService>.Instance);
HttpResponseMessage GeminiReply(object result) => new(HttpStatusCode.OK)
{
    Content = new StringContent(JsonSerializer.Serialize(new
    {
        candidates = new[] { new { content = new { parts = new[] { new { text = JsonSerializer.Serialize(result) } } } } }
    }), Encoding.UTF8, "application/json")
};
async Task<bool> Throws(GeminiTriageService service)
{
    try { await service.CreateDraftAsync(new SupportRequest("Test User", "test@example.com", "Login fails.")); return false; }
    catch (TriageUnavailableException) { return true; }
}

var request = new SupportRequest("Test User", "test@example.com", "Login error before a customer meeting.");
HttpRequestMessage? sent = null;
var ok = await Gemini(message =>
{
    sent = message;
    return GeminiReply(new { title = "Login blocked", summary = "User cannot log in.", category = "AccessRequest",
        priority = "High", team = "ITSupport", explanation = "Login problem with a deadline." });
}).CreateDraftAsync(request);
Check(ok.Category == Category.AccessRequest && ok.Priority == Priority.High && ok.Team == SupportTeam.ITSupport && ok.Title == "Login blocked",
    "Gemini response is mapped to a draft");
Check(ok.Explanation.Contains("Gemini") && ok.Explanation.Contains("reviewer must confirm"), "Explanation names Gemini and requires review");
Check(sent!.Headers.GetValues("x-goog-api-key").Single() == "test-key" && sent.RequestUri!.AbsolutePath.EndsWith(":generateContent"),
    "Request uses API key header and generateContent endpoint");
Check(await Throws(Gemini(_ => GeminiReply(new { title = "t", summary = "s", category = "Nonsense", priority = "High", team = "ITSupport", explanation = "x" }))),
    "Invalid category from Gemini is rejected");
Check(await Throws(Gemini(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError))), "HTTP error surfaces as TriageUnavailableException");
Check(await Throws(Gemini(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"candidates\":[]}") })), "Empty Gemini response is rejected");
Check(await Throws(Gemini(_ => GeminiReply(new { }), apiKey: "")), "Missing API key is reported");

// Ticket store, review flow and validation (SQLite) with a stub triage service.
var ticketDb = NewDb();
var store = new TicketStore(ticketDb, new StubTriage());
Check((await store.AllAsync()).Count == 0, "Store starts empty");
var added = await store.AddAsync(new SupportRequest("Test User", "test@example.com", "Please help with this report."));
Check(added.Status == TicketStatus.PendingReview && added.Id > 0, "New requests never enter queue automatically");
var edited = new ReviewInput { Title = "Reviewed title", Summary = "A reviewer clarified the request.",
    Category = Category.Bug, Priority = Priority.High, Team = SupportTeam.Engineering };
Check(await store.DecideAsync(added.Id, edited, TicketStatus.Approved), "Approve a pending draft");
var approved = await store.FindAsync(added.Id);
Check(approved?.Draft.Title == edited.Title && approved.Draft.Team == SupportTeam.Engineering && approved.ReviewedAt is not null && approved.Status == TicketStatus.Approved,
    "Human edits and review time saved");
Check(!await store.DecideAsync(added.Id, edited, TicketStatus.Rejected), "Repeated decisions cannot overwrite completed review");
var rejected = await store.AddAsync(new SupportRequest("Test User", "test@example.com", "This is a duplicate request."));
Check(await store.DecideAsync(rejected.Id, edited, TicketStatus.Rejected) && (await store.FindAsync(rejected.Id))?.Status == TicketStatus.Rejected, "Reject pending draft");
Check(!await store.DecideAsync(99999, edited, TicketStatus.Approved), "Unknown draft cannot be approved");
var parallelDraft = await store.AddAsync(new SupportRequest("Test User", "test@example.com", "Concurrent review example."));
var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => store.DecideAsync(parallelDraft.Id, edited, TicketStatus.Approved)));
Check(results.Count(won => won) == 1, "Exactly one concurrent review succeeds");
var reloaded = new TicketStore(ticketDb, new StubTriage());
Check((await reloaded.AllAsync()).Count == 3 && (await reloaded.FindAsync(added.Id))?.Draft.Title == edited.Title, "Tickets are still there for a new store instance (database persistence)");
var validation = new List<ValidationResult>();
var invalidRequest = new RequestInput { RequesterName = " ", RequesterEmail = "invalid", Description = "short" };
Check(!Validator.TryValidateObject(invalidRequest,
    new ValidationContext(invalidRequest), validation, true), "Invalid submission rejected by model validation");
var invalidReview = new ReviewInput { Title = "Valid title", Summary = "Valid summary content", Category = (Category)999 };
Check(!Validator.TryValidateObject(invalidReview, new ValidationContext(invalidReview), [], true), "Undefined category values rejected");

// Accounts, team routing and access scoping.
var auth = new AuthOptions
{
    DemoPassword = "Test@1234",
    AdminSignupCode = "Code-1",
    Users =
    [
        new UserSeed { Email = "emp@example.com", Name = "Emp", Role = UserRole.Employee, Team = SupportTeam.HRSupport },
        new UserSeed { Email = "hr@example.com", Name = "HR Admin", Role = UserRole.TeamAdmin, Team = SupportTeam.HRSupport },
        new UserSeed { Email = "it@example.com", Name = "IT Admin", Role = UserRole.TeamAdmin, Team = SupportTeam.ITSupport }
    ]
};
var accountDb = NewDb();
var users = Users(auth, accountDb);
Check(users.Validate("HR@example.com", "Test@1234")?.Name == "HR Admin", "Valid login succeeds (email is case-insensitive)");
Check(users.Validate("hr@example.com", "wrong") is null && users.Validate("nobody@example.com", "Test@1234") is null, "Wrong password and unknown user are rejected");
Check(Users(new AuthOptions { Users = auth.Users }).Validate("hr@example.com", "") is null, "No accounts work when Auth:DemoPassword is unset");
var employee = users.Validate("emp@example.com", "Test@1234")!;
Check(employee.Team is null && employee.ToPrincipal().AdminTeam() is null, "Employees have no admin team even if one is configured");
Check(users.Validate("hr@example.com", "Test@1234")!.ToPrincipal().AdminTeam() == SupportTeam.HRSupport, "Admin principal carries its team");
Check(users.Validate("it@example.com", "Test@1234")!.ToPrincipal().AdminTeam() == SupportTeam.ITSupport, "Each admin gets a different team");

var signedUp = users.Register("New Person", "new.person@example.com", "MyOwnPass1");
Check(signedUp is { Role: UserRole.Employee, Team: null } && users.Validate("NEW.person@example.com", "MyOwnPass1") is not null, "Sign-up creates an Employee who can sign in");
Check(users.Register("Impostor", "HR@example.com", "MyOwnPass1") is null && users.Validate("hr@example.com", "MyOwnPass1") is null, "Sign-up cannot take over an existing account");
Check(users.Validate("new.person@example.com", "Test@1234") is null, "Sign-up accounts do not use the demo password");
var badSignUp = new RegisterInput { Name = "A", Email = "a@example.com", Password = "short", ConfirmPassword = "different" };
Check(!Validator.TryValidateObject(badSignUp, new ValidationContext(badSignUp), [], true), "Weak or mismatched sign-up passwords are rejected");
Check(users.AdminCodeMatches("Code-1") && !users.AdminCodeMatches("code-1") && !users.AdminCodeMatches("") && !users.AdminCodeMatches(null), "Only the exact admin access code is accepted");
Check(!Users(new AuthOptions()).AdminCodeMatches(""), "Admin sign-up is disabled when no code is configured");
var newAdmin = users.Register("Eve Eng", "eve.eng@example.com", "MyOwnPass1", SupportTeam.Engineering);
Check(newAdmin is { Role: UserRole.TeamAdmin, Team: SupportTeam.Engineering } && users.Validate("eve.eng@example.com", "MyOwnPass1")!.ToPrincipal().AdminTeam() == SupportTeam.Engineering,
    "Admin sign-up creates a team admin scoped to the chosen team");

// Signed-up accounts live in the database, so a new UserStore (a restart) still has them.
var restarted = Users(auth, accountDb);
Check(restarted.Validate("eve.eng@example.com", "MyOwnPass1")?.Team == SupportTeam.Engineering && restarted.Validate("new.person@example.com", "MyOwnPass1")?.Role == UserRole.Employee,
    "Signed-up accounts are still there after a restart");
Check(restarted.Register("Dup", "NEW.PERSON@example.com", "MyOwnPass3") is null && restarted.Validate("hr@example.com", "Test@1234") is not null,
    "Reloaded accounts block duplicates and seeds still work");
await using (var raw = accountDb.CreateDbContext())
{
    var stored = await raw.Users.AsNoTracking().ToListAsync();
    Check(stored.Count == 2 && stored.All(row => !row.PasswordHash.Contains("MyOwnPass")), "Database holds password hashes, not plain passwords");
}
await using (var raw = accountDb.CreateDbContext())
{
    raw.Users.Add(new UserEntity { Email = "HR@example.com", Name = "Shadow", Role = UserRole.Employee, PasswordHash = "x", CreatedAtUtc = DateTime.UtcNow });
    await raw.SaveChangesAsync();
}
Check(Users(auth, accountDb).Validate("hr@example.com", "Test@1234")?.Name == "HR Admin", "Configured seed accounts win over a stored account with the same email");

// One-time import of the old users.json file.
var legacyHasher = new PasswordHasher<AppUser>();
AppUser Legacy(string email, UserRole role, SupportTeam? team) { var user = new AppUser(email, "Legacy", role, team, ""); return user with { PasswordHash = legacyHasher.HashPassword(user, "LegacyPass1") }; }
var legacyFile = Path.Combine(tempDir, "users.json");
File.WriteAllText(legacyFile, JsonSerializer.Serialize(new[]
{
    Legacy("old.emp@example.com", UserRole.Employee, null),
    Legacy("old.admin@example.com", UserRole.TeamAdmin, SupportTeam.HRSupport),
    Legacy("broken.admin@example.com", UserRole.TeamAdmin, null)
}, new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } }));
var legacyDb = NewDb();
var imported = Users(new AuthOptions { DemoPassword = "Test@1234", UsersFile = legacyFile }, legacyDb);
Check(imported.Validate("old.emp@example.com", "LegacyPass1") is not null && imported.Validate("old.admin@example.com", "LegacyPass1")?.Team == SupportTeam.HRSupport
    && imported.Validate("broken.admin@example.com", "LegacyPass1") is null, "Old users.json accounts are imported (invalid entries skipped)");
Check(!File.Exists(legacyFile) && File.Exists(legacyFile + ".migrated"), "Imported file is renamed, not deleted");
Check(Users(new AuthOptions { DemoPassword = "Test@1234" }, legacyDb).Validate("old.emp@example.com", "LegacyPass1") is not null, "Imported accounts persist in the database");

// Team routing and per-user visibility.
var routing = new TicketStore(NewDb(), new StubTriage());
await routing.AddAsync(new SupportRequest("Emp", "emp@example.com", "General question."));
Check((await routing.ForTeamAsync(SupportTeam.AnalyticsSupport)).Count == 1 && (await routing.ForTeamAsync(SupportTeam.HRSupport)).Count == 0, "Tickets are visible only to the owning team");
Check((await routing.ForRequesterAsync("EMP@example.com")).Count == 1 && (await routing.ForRequesterAsync("other@example.com")).Count == 0, "Requesters see only their own tickets");
var routed = (await routing.AllAsync()).Single();
await routing.DecideAsync(routed.Id, new ReviewInput { Title = "Moved to HR", Summary = "Rerouted by reviewer.", Category = Category.HRRequest, Priority = Priority.Low, Team = SupportTeam.HRSupport },
    TicketStatus.Approved, "Reviewer");
Check((await routing.ForTeamAsync(SupportTeam.HRSupport)).Count == 1 && (await routing.ForTeamAsync(SupportTeam.AnalyticsSupport)).Count == 0, "Changing the team reroutes the ticket");
Check((await routing.FindAsync(routed.Id))?.ReviewedBy == "Reviewer", "Reviewer name is recorded");
var ordered = new TicketStore(NewDb(), new StubTriage());
var firstTicket = await ordered.AddAsync(new SupportRequest("A", "a@example.com", "First request."));
var secondTicket = await ordered.AddAsync(new SupportRequest("B", "b@example.com", "Second request."));
Check((await ordered.AllAsync()).Select(ticket => ticket.Id).SequenceEqual([secondTicket.Id, firstTicket.Id]), "Newest tickets are listed first");
Console.WriteLine($"\nAll {checks} checks passed.");

sealed class TestDbFactory(string path) : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={path}").Options;
    public AppDbContext CreateDbContext() => new(options);
}

sealed class StubTriage : ITriageService
{
    public Task<TriageResult> CreateDraftAsync(SupportRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TriageResult("Stub title", "Stub summary", Category.GeneralSupport, Priority.Medium, SupportTeam.AnalyticsSupport, "Stub."));
}

sealed class StubFactory(Func<HttpRequestMessage, HttpResponseMessage> respond) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(new Handler(respond)) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/") };
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
