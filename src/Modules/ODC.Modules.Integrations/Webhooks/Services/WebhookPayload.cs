using System.Text.Json;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// The bodies of the deliveries. They hold identifiers, numbers and states only — never a title, a name, an address or a
/// file: whoever needs more asks the API with a key, whose permissions decide.
/// </summary>
internal static class WebhookPayload
{
    /// <summary>
    /// The form of the bodies.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// The body of an event of a document.
    /// </summary>
    /// <param name="id">The delivery.</param>
    /// <param name="type">The public name of the event.</param>
    /// <param name="occurredAt">When it happened.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="document">Where the document stands.</param>
    /// <param name="actorId">Who acted, or <see langword="null"/> for the cabinet itself or a person without an account.</param>
    /// <returns>The JSON.</returns>
    public static string OfDocument(Guid id, string type, DateTimeOffset occurredAt, Organization organization, DocumentSigningFactsDto document, Guid? actorId)
        => Write(id, type, occurredAt, organization, new
        {
            documentId = document.Id,
            number = document.RegistrationNumber,
            status = document.Stage.ToString(),
            authorId = document.AuthorId,
            actorId,
            awaitingSignerIds = document.AwaitingSigners,
            submittedAt = document.SubmittedAt?.ToUniversalTime(),
            completedAt = document.CompletedAt?.ToUniversalTime(),
        });

    /// <summary>
    /// The body of an event of a round of acquaintance: numbers, never who the people are.
    /// </summary>
    /// <param name="id">The delivery.</param>
    /// <param name="type">The public name of the event.</param>
    /// <param name="occurredAt">When it happened.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="round">The round.</param>
    /// <returns>The JSON.</returns>
    public static string OfAcquaintance(Guid id, string type, DateTimeOffset occurredAt, Organization organization, AcquaintanceFactsDto round)
        => Write(id, type, occurredAt, organization, new
        {
            documentId = round.DocumentId,
            number = round.RegistrationNumber,
            roundId = round.RoundId,
            startedById = round.StartedById,
            recipients = round.Recipients,
            completedAt = round.CompletedAt?.ToUniversalTime(),
        });

    /// <summary>
    /// The body of a test.
    /// </summary>
    /// <param name="id">The delivery.</param>
    /// <param name="type">The name of the event.</param>
    /// <param name="occurredAt">When it was asked for.</param>
    /// <param name="organization">The organization.</param>
    /// <returns>The JSON.</returns>
    public static string OfTest(Guid id, string type, DateTimeOffset occurredAt, Organization organization)
        => Write(id, type, occurredAt, organization, new { });

    /// <summary>
    /// Writes a body.
    /// </summary>
    /// <param name="id">The delivery.</param>
    /// <param name="type">The name of the event.</param>
    /// <param name="createdAt">When it happened.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="data">What it is about.</param>
    /// <returns>The JSON.</returns>
    private static string Write(Guid id, string type, DateTimeOffset createdAt, Organization organization, object data)
        => JsonSerializer.Serialize(
            new { id, type, createdAt = createdAt.ToUniversalTime(), organization = new { id = organization.Id, code = organization.Code }, data },
            Json);
}
