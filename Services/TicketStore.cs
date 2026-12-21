using AutomatedRequestTriage.Models;
using Microsoft.EntityFrameworkCore;

namespace AutomatedRequestTriage.Services;

public sealed class TicketStore(IDbContextFactory<AppDbContext> dbFactory, ITriageService triage)
{
    public Task<IReadOnlyList<Ticket>> AllAsync(CancellationToken cancellationToken = default) => QueryAsync(tickets => tickets, cancellationToken);

    public Task<IReadOnlyList<Ticket>> ForTeamAsync(SupportTeam team, CancellationToken cancellationToken = default) =>
        QueryAsync(tickets => tickets.Where(ticket => ticket.Team == team), cancellationToken);

    public Task<IReadOnlyList<Ticket>> ForRequesterAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim().ToLower();
        return QueryAsync(tickets => tickets.Where(ticket => ticket.RequesterEmail.ToLower() == normalized), cancellationToken);
    }

    public async Task<Ticket?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return (await db.Tickets.AsNoTracking().FirstOrDefaultAsync(ticket => ticket.Id == id, cancellationToken))?.ToTicket();
    }

    public async Task<Ticket> AddAsync(SupportRequest request, CancellationToken cancellationToken = default)
    {
        var draft = await triage.CreateDraftAsync(request, cancellationToken);
        var entity = TicketEntity.From(request, draft, DateTime.UtcNow);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        db.Tickets.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return entity.ToTicket();
    }

    // The status check and update are one SQL statement, so exactly one concurrent reviewer wins.
    public async Task<bool> DecideAsync(int id, ReviewInput input, TicketStatus decision, string? reviewedBy = null, CancellationToken cancellationToken = default)
    {
        if (decision is not (TicketStatus.Approved or TicketStatus.Rejected)) return false;
        var title = input.Title.Trim();
        var summary = input.Summary.Trim();
        var reviewedAt = DateTime.UtcNow;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var changed = await db.Tickets.Where(ticket => ticket.Id == id && ticket.Status == TicketStatus.PendingReview)
            .ExecuteUpdateAsync(set => set
                .SetProperty(ticket => ticket.Title, title)
                .SetProperty(ticket => ticket.Summary, summary)
                .SetProperty(ticket => ticket.Category, input.Category)
                .SetProperty(ticket => ticket.Priority, input.Priority)
                .SetProperty(ticket => ticket.Team, input.Team)
                .SetProperty(ticket => ticket.Status, decision)
                .SetProperty(ticket => ticket.ReviewedAtUtc, reviewedAt)
                .SetProperty(ticket => ticket.ReviewedBy, reviewedBy), cancellationToken);
        return changed == 1;
    }

    private async Task<IReadOnlyList<Ticket>> QueryAsync(Func<IQueryable<TicketEntity>, IQueryable<TicketEntity>> filter, CancellationToken cancellationToken)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var rows = await filter(db.Tickets.AsNoTracking()).OrderByDescending(ticket => ticket.CreatedAtUtc).ThenByDescending(ticket => ticket.Id)
            .ToListAsync(cancellationToken);
        return rows.Select(row => row.ToTicket()).ToArray();
    }
}
