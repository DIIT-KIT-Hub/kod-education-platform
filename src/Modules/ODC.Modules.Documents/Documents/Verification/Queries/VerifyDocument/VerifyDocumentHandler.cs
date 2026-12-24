using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// Looks a code up in the organization it names, as the server. The question to a database is asked in every case — for an
/// organization that is unknown or suspended, of another one and for a hash no code has —, so neither the answer nor its
/// time tells which organizations the cabinet serves. Nothing is written: no audit entry, no counter.
/// </summary>
/// <param name="scopes">Creates the scope of the organization.</param>
/// <param name="registry">The organizations.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="throttle">Keeps the codes that lead nowhere from filling the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class VerifyDocumentHandler(IServiceScopeFactory scopes, OrganizationRegistry registry, OrganizationSchema schema, LogThrottle throttle, ILogger<VerifyDocumentHandler> logger)
    : IRequestHandler<VerifyDocumentQuery, Result<VerifiedDocumentDto>>
{
    /// <summary>
    /// The error code of whatever leads nowhere.
    /// </summary>
    internal const string NotFoundCode = "verification_not_found";

    /// <inheritdoc />
    public async Task<Result<VerifiedDocumentDto>> HandleAsync(VerifyDocumentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var address = VerificationAddress.Read(request.Code);
        var organizations = await registry.GetAllAsync(cancellationToken);
        var named = address is null
            ? null
            : organizations.FirstOrDefault(o => o.IsActive && string.Equals(o.Code, address.OrganizationCode, StringComparison.OrdinalIgnoreCase));
        if (named is not null && !schema.IsReady(named))
        {
            // Its database is behind or down: "not found" would call a genuine copy a forgery (503, try later).
            throw new OrganizationUnavailableException("The organization of a verification code is not ready.");
        }

        VerifiedDocumentDto? document = null;
        var hash = named is null ? VerificationCodes.HashOfNothing : VerificationCodes.HashOf(address!.Code);
        if ((named ?? organizations.FirstOrDefault(schema.IsReady)) is { } organization)
        {
            await OrganizationScopes.RunAsServerAsync(
                scopes,
                organization,
                async services => document = await services.GetRequiredService<PublicVerification>().FindAsync(hash, cancellationToken));
        }

        if (document is not null)
        {
            return document;
        }

        if (throttle.Count("document-verification") is { } count)
        {
            LogNotFound(logger, count);
        }

        return new Error(NotFoundCode, Texts.T("За цією адресою немає документа. Можливо, код введено з помилкою або його відкликали."), ErrorType.NotFound);
    }

    /// <summary>
    /// Logs that codes led nowhere (never a code itself).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Public verification codes that lead nowhere were asked for ({Count} since the last line)")]
    private static partial void LogNotFound(ILogger logger, int count);
}
