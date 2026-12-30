namespace ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;

/// <summary>
/// The numbers beside the page of the files in the menu and beside its tabs.
/// </summary>
/// <param name="Exports">How many exports ended and were not seen yet.</param>
/// <param name="Imports">How many imports ended or wait for the confirmation and were not seen yet.</param>
public sealed record UnseenJobsDto(int Exports, int Imports);
