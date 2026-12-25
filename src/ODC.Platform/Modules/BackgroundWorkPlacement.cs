namespace ODC.Platform.Modules;

/// <summary>
/// Where a background service runs. One is registered for every service, also for those this process leaves to another
/// one, so a test can hold the whole table against the roles.
/// </summary>
/// <param name="Service">The background service.</param>
/// <param name="Place">Its place.</param>
public sealed record BackgroundWorkPlacement(Type Service, WorkPlace Place);
