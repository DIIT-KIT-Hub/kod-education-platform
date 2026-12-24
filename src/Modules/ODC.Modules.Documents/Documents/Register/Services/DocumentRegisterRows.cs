using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;

namespace ODC.Modules.Documents.Documents.Register.Services;

/// <summary>
/// The documents of the register that match a request.
/// </summary>
/// <param name="Documents">The documents, in the order of the request.</param>
/// <param name="Withheld">
/// Those shown to the user by what they were sent, while the author corrects them
/// (<see cref="DocumentVisibility.GetWithheldAsync"/>).
/// </param>
internal sealed record DocumentRegisterRows(IOrderedQueryable<Document> Documents, IQueryable<Guid> Withheld);
