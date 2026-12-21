using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AutomatedRequestTriage.Models;
using AutomatedRequestTriage.Services;

namespace AutomatedRequestTriage.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;

    public HomeController(ILogger<HomeController> logger)
    {
        _logger = logger;
    }

    public async Task<IActionResult> Index([FromServices] TicketStore store)
    {
        if (User.AdminTeam() is not { } team) return RedirectToAction("Mine", "Requests");
        ViewData["Team"] = team.Label();
        var tickets = await store.ForTeamAsync(team);
        return View(new DashboardPage(tickets.Where(ticket => ticket.Status == TicketStatus.PendingReview).ToArray(),
            tickets.Where(ticket => ticket.Status == TicketStatus.Approved).ToArray(),
            tickets.Count(ticket => ticket.Status == TicketStatus.Rejected)));
    }

    [AllowAnonymous]
    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
