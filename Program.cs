using AutomatedRequestTriage.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var databasePath = Path.GetFullPath(builder.Configuration["Database:Path"] ?? "App_Data/triage.db", builder.Environment.ContentRootPath);
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite($"Data Source={databasePath}"));

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});
// Every endpoint requires sign-in unless marked [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection("Auth"));
builder.Services.PostConfigure<AuthOptions>(options =>
{
    if (options.UsersFile.Length > 0 && !Path.IsPathRooted(options.UsersFile))
        options.UsersFile = Path.Combine(builder.Environment.ContentRootPath, options.UsersFile);
});
builder.Services.AddSingleton<UserStore>();
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection("Gemini"));
builder.Services.AddHttpClient(GeminiTriageService.HttpClientName,
    client => client.BaseAddress = new Uri("https://generativelanguage.googleapis.com/"));
builder.Services.AddSingleton<ITriageService, GeminiTriageService>();
builder.Services.AddSingleton<TicketStore>();

var app = builder.Build();

DbSetup.Prepare(app.Services.GetRequiredService<IDbContextFactory<AppDbContext>>(), databasePath);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
