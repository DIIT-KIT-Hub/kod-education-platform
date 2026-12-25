namespace ODC.Processing.Core.Conversion;

/// <summary>
/// How a run of the converter ended.
/// </summary>
public enum ConversionVerdict
{
    /// <summary>
    /// It ended well, with a result where one was asked for.
    /// </summary>
    Done,

    /// <summary>
    /// It could not be run, or its files could not be written or read.
    /// </summary>
    NotRun,

    /// <summary>
    /// It ended with an error code.
    /// </summary>
    EndedWithError,

    /// <summary>
    /// It did not end in time and was stopped.
    /// </summary>
    TimedOut,

    /// <summary>
    /// It wrote more than a result may take and was stopped.
    /// </summary>
    TooLarge,

    /// <summary>
    /// It ended without a result of an acceptable size.
    /// </summary>
    NoResult,
}
