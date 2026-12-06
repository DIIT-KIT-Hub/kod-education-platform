using Microsoft.EntityFrameworkCore;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// Failures of the domain and of concurrent changes become results; other exceptions are not hidden.
/// </summary>
public sealed class DomainFailureTests
{
    [Fact]
    public async Task A_broken_domain_rule_becomes_a_validation_error()
    {
        var result = await DomainErrors.RunGuardedAsync(static () => throw new DomainException("Назва обов'язкова."));

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal("Назва обов'язкова.", result.Error?.Message);
    }

    [Fact]
    public async Task A_concurrent_change_becomes_a_conflict()
    {
        var result = await DomainErrors.RunGuardedAsync<int>(static () => throw new DbUpdateConcurrencyException());

        Assert.Equal(ErrorType.Conflict, result.Error?.Type);
        Assert.Equal("Дані щойно змінив інший користувач. Оновіть сторінку та спробуйте ще раз.", result.Error?.Message);
    }

    [Fact]
    public async Task Other_exceptions_are_not_hidden_and_success_passes_through()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(static () => DomainErrors.RunGuardedAsync(static () => throw new InvalidOperationException()));

        Assert.Equal(5, (await DomainErrors.RunGuardedAsync(static () => Task.FromResult(Result<int>.Success(5)))).Value);
    }
}
