namespace ClipboardManager;

internal enum FileJumpCandidateCollectionPhase { Initial, Final }
internal enum FileJumpCandidateCollectionOutcome { Succeeded, Cancelled, Failed }
internal enum FileJumpCandidateCollectionFailureStage { None, Quick, Full, QuietWait }

internal sealed record FileJumpCandidateCollectionResult(
    FileJumpCandidateCollectionTicket Ticket,
    FileJumpCandidateCollectionPhase Phase,
    FileJumpCandidateCollectionOutcome Outcome,
    IReadOnlyList<FileJumpCandidate> Candidates,
    FileJumpCandidateCollectionFailureStage FailureStage,
    string FailureSummary)
{
    private const int MaximumFailureSummaryLength = 512;

    internal static FileJumpCandidateCollectionResult Succeeded(
        FileJumpCandidateCollectionTicket ticket,
        FileJumpCandidateCollectionPhase phase,
        IReadOnlyList<FileJumpCandidate> candidates) =>
        new(ticket, phase, FileJumpCandidateCollectionOutcome.Succeeded, candidates,
            FileJumpCandidateCollectionFailureStage.None, "");

    internal static FileJumpCandidateCollectionResult Cancelled(
        FileJumpCandidateCollectionTicket ticket,
        FileJumpCandidateCollectionPhase phase) =>
        new(ticket, phase, FileJumpCandidateCollectionOutcome.Cancelled, [],
            FileJumpCandidateCollectionFailureStage.None, "");

    internal static FileJumpCandidateCollectionResult Failed(
        FileJumpCandidateCollectionTicket ticket,
        FileJumpCandidateCollectionPhase phase,
        FileJumpCandidateCollectionFailureStage failureStage,
        string failureSummary) =>
        new(ticket, phase, FileJumpCandidateCollectionOutcome.Failed, [], failureStage,
            failureSummary.Length <= MaximumFailureSummaryLength
                ? failureSummary
                : failureSummary[..MaximumFailureSummaryLength]);
}
