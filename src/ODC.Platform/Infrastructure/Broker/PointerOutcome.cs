namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// What became of a pointer a worker took from the broker. Whatever it is, the pointer is acknowledged: the rows it
/// names keep their own state, and the dispatcher finds those that still wait.
/// </summary>
internal enum PointerOutcome
{
    /// <summary>
    /// The rows were given to their handlers (a handler that failed is the row's attempt, not the pointer's).
    /// </summary>
    Delivered,

    /// <summary>
    /// No row it names waits: delivered already, dead, tried again later, or never written.
    /// </summary>
    Nothing,

    /// <summary>
    /// The organization is unknown or its database is not ready.
    /// </summary>
    Unavailable,

    /// <summary>
    /// The database's outbox was being delivered by others for too long, or the delivery took too long.
    /// </summary>
    PutOff,

    /// <summary>
    /// The database did not answer.
    /// </summary>
    Failed,
}
