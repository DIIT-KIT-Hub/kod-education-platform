namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// How a push service answered a message.
/// </summary>
internal enum PushOutcome
{
    /// <summary>It took the message.</summary>
    Taken = 0,

    /// <summary>The subscription is gone for good: the browser took it back.</summary>
    Gone = 1,

    /// <summary>It refused the message.</summary>
    Refused = 2,

    /// <summary>It did not answer in time, is down or asked to wait.</summary>
    Unavailable = 3,
}
