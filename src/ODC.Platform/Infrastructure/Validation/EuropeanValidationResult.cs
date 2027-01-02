namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// How a request to the European validation service ended.
/// </summary>
public enum EuropeanValidationResult
{
    /// <summary>The file was checked.</summary>
    Done = 0,

    /// <summary>The service cannot check this file: its tool reads no signature in it, or could not finish.</summary>
    Refused = 1,

    /// <summary>Every place is taken, or the service has no current trusted lists.</summary>
    Busy = 2,

    /// <summary>There is no service, or it does not answer as it should.</summary>
    Unavailable = 3,
}
