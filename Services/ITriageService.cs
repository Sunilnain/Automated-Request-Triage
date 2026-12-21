using AutomatedRequestTriage.Models;

namespace AutomatedRequestTriage.Services;

public sealed class TriageUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public interface ITriageService
{
    Task<TriageResult> CreateDraftAsync(SupportRequest request, CancellationToken cancellationToken = default);
}