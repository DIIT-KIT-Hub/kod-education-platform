using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// A module's traces of people that only remember whom they were asked to forget.
/// </summary>
internal sealed class RecordingTraces : IMemberTraces
{
    /// <summary>
    /// Gets the people, once per call and person.
    /// </summary>
    public List<Guid> Forgotten { get; } = [];

    /// <inheritdoc />
    public Task ForgetAsync(OrganizationDbContext organization, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken)
    {
        Forgotten.AddRange(members);
        return Task.CompletedTask;
    }
}
