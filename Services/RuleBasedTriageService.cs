// Disabled: triage now uses GeminiTriageService. Kept for future use as a fallback.
// To re-enable, uncomment this file and register it in Program.cs.
//
// using System.Text.RegularExpressions;
// using AutomatedRequestTriage.Models;
//
// namespace AutomatedRequestTriage.Services;
//
// public sealed class RuleBasedTriageService : ITriageService
// {
//     public Task<TriageResult> CreateDraftAsync(SupportRequest request, CancellationToken cancellationToken = default)
//         => Task.FromResult(CreateDraft(request));
//
//     public TriageResult CreateDraft(SupportRequest request)
//     {
//         var description = Regex.Replace(request.Description.Trim(), @"\s+", " ");
//         var access = Match(description, @"\b(access|login|log\s+in|sign\s+in|account|permissions?|password)\b");
//         var bug = Match(description, @"\b(errors?|crash(?:es|ed|ing)?|bugs?|broken|fails?|failed)\b");
//         var urgent = Match(description, @"\b(urgent|time[- ]sensitive|customer meeting|blocked|outage|asap)\b");
//         var low = Match(description, @"\b(low[- ]priority|no rush|not urgent|whenever|next month)\b");
//
//         // Access wins when both access and bug words occur, so login errors reach IT first.
//         var category = access.Success ? Category.AccessRequest : bug.Success ? Category.Bug : Category.GeneralSupport;
//         var team = category switch
//         {
//             Category.AccessRequest => SupportTeam.ITSupport,
//             Category.Bug => SupportTeam.Engineering,
//             _ => SupportTeam.AnalyticsSupport
//         };
//         // Remove explicit de-escalation phrases before checking urgency; "not urgent" is not urgent.
//         var urgencyText = Regex.Replace(description, @"\b(not urgent|no rush|low[- ]priority)\b", "", RegexOptions.IgnoreCase);
//         urgent = Match(urgencyText, @"\b(urgent|time[- ]sensitive|customer meeting|blocked|outage|asap)\b");
//         // Real urgency wins over low-priority wording; otherwise unmatched requests default to Medium.
//         var priority = urgent.Success ? Priority.High : low.Success ? Priority.Low : Priority.Medium;
//         var categoryReason = access.Success ? $"Access wording '{access.Value}' suggests Access Request and IT Support."
//             : bug.Success ? $"Issue wording '{bug.Value}' suggests Bug and Engineering."
//             : "No access or bug keywords matched; General Support and Analytics Support are the fallback.";
//         var priorityReason = urgent.Success ? $"Urgency wording '{urgent.Value}' suggests High priority."
//             : low.Success ? $"Timing wording '{low.Value}' suggests Low priority."
//             : "No urgency or low-priority wording matched; Medium is the default.";
//         return new TriageResult(Shorten(description, 90), Shorten(description, 360), category, priority, team,
//             $"{categoryReason} {priorityReason} This is a rule-based suggestion, not a certain classification; a reviewer must confirm it.");
//     }
//
//     private static Match Match(string text, string pattern) => Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
//     private static string Shorten(string text, int length)
//     {
//         if (text.Length <= length) return text;
//         var boundary = text.LastIndexOf(' ', length - 3, length - 3);
//         return text[..(boundary > length / 2 ? boundary : length - 3)].TrimEnd() + "...";
//     }
// }
