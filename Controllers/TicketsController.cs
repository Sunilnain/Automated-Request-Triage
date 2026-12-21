using AutomatedRequestTriage.Models;
using AutomatedRequestTriage.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutomatedRequestTriage.Controllers;

[Authorize(Roles = nameof(UserRole.TeamAdmin))]
public class TicketsController(TicketStore store) : Controller
{
    public async Task<IActionResult> Index(Category? category, Priority? priority)
    {
        if (User.AdminTeam() is not { } team) return Forbid();
        ViewData["Team"] = team.Label();
        var tickets = (await store.ForTeamAsync(team)).Where(ticket => ticket.Status == TicketStatus.Approved)
            .Where(ticket => category is null || ticket.Draft.Category == category)
            .Where(ticket => priority is null || ticket.Draft.Priority == priority).ToArray();
        return View(new QueuePage(tickets, category, priority));
    }
}