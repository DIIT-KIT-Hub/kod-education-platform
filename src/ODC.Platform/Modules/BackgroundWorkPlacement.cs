namespace ODC.Platform.Modules;

/// <summary>
/// Where a background service runs and what it does during a maintenance. One is registered for every service, also for those this process leaves to another
/// one, so a test can hold the whole table against the roles.
/// </summary>
/// <param name="Service">The background service.</param>
/// <param name="Place">Its place.</param>
/// <param name="Maintenance">Whether it goes on or waits while the cabinet is read-only or closed (ADR 0011).</param>
public sealed record BackgroundWorkPlacement(Type Service, WorkPlace Place, DuringMaintenance Maintenance);
