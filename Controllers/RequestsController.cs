using AutomatedRequestTriage.Models;
using AutomatedRequestTriage.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutomatedRequestTriage.Controllers;

public class RequestsController(TicketStore store) : Controller
{
    [HttpGet]
    public IActionResult Submit() => View(new RequestInput());

    public async Task<IActionResult> Mine(CancellationToken cancellationToken) => View(await store.ForRequesterAsync(User.UserEmail(), cancellationToken));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(RequestInput input, CancellationToken cancellationToken)
    {
        // Identity comes from the signed-in account, never from the form.
        input.RequesterName = User.UserName();
        input.RequesterEmail = User.UserEmail();
        input.Description = input.Description?.Trim() ?? "";
        ModelState.Clear();
        if (!TryValidateModel(input)) return View(input);
        Ticket ticket;
        try
        {
            ticket = await store.AddAsync(new SupportRequest(input.RequesterName, input.RequesterEmail, input.Description), cancellationToken);
        }
        catch (TriageUnavailableException)
        {
            ModelState.AddModelError("", "AI triage is unavailable right now. Your request was not saved; please try again.");
            return View(input);
        }
        TempData["Success"] = $"Request #{ticket.Id} submitted and routed to {ticket.Draft.Team.Label()} for review.";
        return RedirectToAction(nameof(Mine));
    }

    [Authorize(Roles = nameof(UserRole.TeamAdmin))]
    public async Task<IActionResult> Drafts(CancellationToken cancellationToken)
    {
        if (User.AdminTeam() is not { } team) return Forbid();
        ViewData["Team"] = team.Label();
        var tickets = await store.ForTeamAsync(team, cancellationToken);
        return View(tickets.Where(ticket => ticket.Status == TicketStatus.PendingReview).ToArray());
    }

    [HttpGet, Authorize(Roles = nameof(UserRole.TeamAdmin))]
    public async Task<IActionResult> Review(int id)
    {
        var ticket = await FindForAdminAsync(id);
        if (ticket is null) return NotFound();
        return View(new ReviewPage(ticket, new ReviewInput { Title = ticket.Draft.Title, Summary = ticket.Draft.Summary,
            Category = ticket.Draft.Category, Priority = ticket.Draft.Priority, Team = ticket.Draft.Team }));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = nameof(UserRole.TeamAdmin))]
    public async Task<IActionResult> Review(int id, [Bind(Prefix = "Input")] ReviewInput input, string decision)
    {
        var ticket = await FindForAdminAsync(id);
        if (ticket is null) return NotFound();
        if (ticket.Status != TicketStatus.PendingReview)
        {
            TempData["Error"] = "This draft has already been reviewed. No changes were made.";
            return RedirectToAction(nameof(Review), new { id });
        }
        if (decision is not ("approve" or "reject")) ModelState.AddModelError("", "Choose Approve or Reject.");
        if (!ModelState.IsValid) return View(new ReviewPage(ticket, input));
        var target = decision == "approve" ? TicketStatus.Approved : TicketStatus.Rejected;
        if (!await store.DecideAsync(id, input, target, User.UserName()))
        {
            TempData["Error"] = "Another review already completed this draft. No changes were made.";
            return RedirectToAction(nameof(Review), new { id });
        }
        TempData["Success"] = target == TicketStatus.Approved
            ? $"Ticket #{id} approved and added to the {input.Team.Label()} queue." : $"Draft #{id} rejected. It was not added to the queue.";
        return target == TicketStatus.Approved ? RedirectToAction("Index", "Tickets") : RedirectToAction(nameof(Drafts));
    }

    // Admins only see tickets routed to their own team; anything else looks like it does not exist.
    private async Task<Ticket?> FindForAdminAsync(int id)
    {
        var ticket = await store.FindAsync(id);
        return ticket is not null && ticket.Draft.Team == User.AdminTeam() ? ticket : null;
    }
}