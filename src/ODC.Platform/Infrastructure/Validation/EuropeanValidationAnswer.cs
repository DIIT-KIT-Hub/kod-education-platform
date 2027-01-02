namespace ODC.Platform.Infrastructure.Validation;

/// <summary>
/// The answer of the European validation service.
/// </summary>
/// <param name="Result">Whether there are conclusions.</param>
/// <param name="Validation">The conclusions, only with <see cref="EuropeanValidationResult.Done"/>.</param>
public sealed record EuropeanValidationAnswer(EuropeanValidationResult Result, EuropeanValidation? Validation = null);
