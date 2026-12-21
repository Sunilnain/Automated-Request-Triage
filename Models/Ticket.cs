using System.ComponentModel.DataAnnotations;

namespace AutomatedRequestTriage.Models;

public enum Category { Bug, AccessRequest, GeneralSupport, HRRequest }
public enum Priority { Low, Medium, High }
public enum SupportTeam { Engineering, AnalyticsSupport, ITSupport, HRSupport }
public enum TicketStatus { PendingReview, Approved, Rejected }

public static class DisplayLabels
{
    public static string Label(this Enum value) => value switch
    {
        Category.AccessRequest => "Access Request",
        Category.GeneralSupport => "General Support",
        Category.HRRequest => "HR Request",
        SupportTeam.AnalyticsSupport => "Analytics Support",
        SupportTeam.ITSupport => "IT Support",
        SupportTeam.HRSupport => "HR Support",
        TicketStatus.PendingReview => "Pending Review",
        _ => value.ToString()
    };
}

public class RequestInput
{
    [Required(ErrorMessage = "Enter the requester's name."), StringLength(100)]
    [Display(Name = "Requester name")]
    public string RequesterName { get; set; } = "";

    [Required(ErrorMessage = "Enter an email address."), EmailAddress(ErrorMessage = "Enter a valid email address."), StringLength(200)]
    [Display(Name = "Requester email")]
    public string RequesterEmail { get; set; } = "";

    [Required(ErrorMessage = "Describe what you need help with."), StringLength(4000, MinimumLength = 10, ErrorMessage = "Use between 10 and 4,000 characters.")]
    [Display(Name = "Request description")]
    public string Description { get; set; } = "";
}

public record SupportRequest(string RequesterName, string RequesterEmail, string Description);
public record TriageResult(string Title, string Summary, Category Category, Priority Priority, SupportTeam Team, string Explanation);
public record Ticket(int Id, SupportRequest Request, TriageResult Draft, TicketStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt = null, string? ReviewedBy = null);

public class ReviewInput
{
    [Required, StringLength(100, MinimumLength = 3)]
    public string Title { get; set; } = "";
    [Required, StringLength(1500, MinimumLength = 10)]
    public string Summary { get; set; } = "";
    [EnumDataType(typeof(Category))]
    public Category Category { get; set; }
    [EnumDataType(typeof(Priority))]
    public Priority Priority { get; set; }
    [EnumDataType(typeof(SupportTeam)), Display(Name = "Suggested team")]
    public SupportTeam Team { get; set; }
}

public record ReviewPage(Ticket Ticket, ReviewInput Input);
public record DashboardPage(IReadOnlyList<Ticket> Pending, IReadOnlyList<Ticket> Approved, int RejectedCount);
public record QueuePage(IReadOnlyList<Ticket> Tickets, Category? Category, Priority? Priority);