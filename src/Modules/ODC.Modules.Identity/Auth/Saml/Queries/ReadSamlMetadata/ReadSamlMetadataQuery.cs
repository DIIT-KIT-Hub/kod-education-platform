using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;

/// <summary>
/// Reads the metadata of a SAML 2.0 provider for the form of its settings.
/// </summary>
/// <param name="Metadata">The document, or nothing to read it from its address.</param>
/// <param name="Address">The address.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ReadSamlMetadataQuery(string? Metadata, string? Address) : IQuery<Result<SamlMetadataDto>>;
