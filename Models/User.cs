using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace AutomatedRequestTriage.Models;

public enum UserRole { Employee, TeamAdmin }

public record AppUser(string Email, string Name, UserRole Role, SupportTeam? Team, string PasswordHash);

public class LoginInput
{
    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email address."), StringLength(200)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Enter your password."), StringLength(200), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public class RegisterInput
{
    [Required(ErrorMessage = "Enter your name."), StringLength(100)]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Enter your email."), EmailAddress(ErrorMessage = "Enter a valid email address."), StringLength(200)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Choose a password."), StringLength(100, MinimumLength = 8, ErrorMessage = "Use at least 8 characters."), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Confirm your password."), Compare(nameof(Password), ErrorMessage = "Passwords do not match."), DataType(DataType.Password), Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";

    // Null means a regular Employee account.
    [Display(Name = "Account type")]
    public SupportTeam? Team { get; set; }

    [StringLength(100), DataType(DataType.Password), Display(Name = "Admin access code")]
    public string? AccessCode { get; set; }
}

public static class UserClaims
{
    private const string TeamClaim = "support_team";

    public static ClaimsPrincipal ToPrincipal(this AppUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Email),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Role, user.Role.ToString())
        };
        if (user.Role == UserRole.TeamAdmin && user.Team is { } team) claims.Add(new Claim(TeamClaim, team.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public static string UserEmail(this ClaimsPrincipal principal) => principal.FindFirstValue(ClaimTypes.Email) ?? "";
    public static string UserName(this ClaimsPrincipal principal) => principal.FindFirstValue(ClaimTypes.Name) ?? "";

    // Null for employees and anonymous users.
    public static SupportTeam? AdminTeam(this ClaimsPrincipal principal) =>
        principal.IsInRole(nameof(UserRole.TeamAdmin)) && Enum.TryParse<SupportTeam>(principal.FindFirstValue(TeamClaim), out var team) ? team : null;
}
