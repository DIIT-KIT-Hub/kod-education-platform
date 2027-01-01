using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Saml.Queries.GetSamlServiceMetadata;

/// <summary>
/// The cabinet's own metadata of SAML 2.0.
/// </summary>
[NoPermission("A provider reads it before anybody signs in: the public addresses of the cabinet and nothing else.")]
public sealed record GetSamlServiceMetadataQuery : IQuery<string>;
