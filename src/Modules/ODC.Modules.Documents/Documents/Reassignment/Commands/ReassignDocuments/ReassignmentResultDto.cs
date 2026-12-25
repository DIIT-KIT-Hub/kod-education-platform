namespace ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;

/// <summary>
/// What a replacement did.
/// </summary>
/// <param name="Replaced">On how many documents the person was replaced.</param>
/// <param name="Skipped">How many documents could not be changed (the preview tells why).</param>
/// <param name="Remaining">How many are left for the next run, beyond the limit of one.</param>
public sealed record ReassignmentResultDto(int Replaced, int Skipped, int Remaining);
