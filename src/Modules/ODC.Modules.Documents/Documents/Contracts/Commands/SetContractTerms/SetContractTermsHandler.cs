using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;

/// <summary>
/// Saves the terms. Those of a document not completed yet are a part of the draft; every change after that is kept with who
/// made it, when and by which supplementary agreement.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Who sees a document.</param>
/// <param name="contracts">Who changes a contract, and whom it may name.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SetContractTermsHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    DocumentService desk,
    ContractDesk contracts,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<SetContractTermsCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SetContractTermsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        // Everything the version sent to the signers is made of is loaded: a correction of the terms keeps it.
        var found = await desk.FindPackageAsync(
            db.Documents.Include(static d => d.Signers).Include(static d => d.Signatures).Include(static d => d.AnnulledSignatures).Include(static d => d.SentVersion).Include(static d => d.Tags).Include(static d => d.Counterparties).Include(static d => d.DocumentType),
            request.Id,
            cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var document = found.Value.Main;
        if (!ContractDesk.HasCard(document))
        {
            return Error.Validation(Texts.T("Умови договору є лише в документа, вид якого позначено як договір."));
        }

        var terms = await db.ContractTerms.FirstOrDefaultAsync(t => t.DocumentId == request.Id, cancellationToken);
        var rights = await contracts.GetRightsAsync(document, terms, cancellationToken);
        if (Check(request, document, terms, rights) is { } refusal)
        {
            return refusal;
        }

        if (terms?.ChangedAt != request.ShownChangedAt)
        {
            return ContractDesk.Changed();
        }

        if (await contracts.CheckNamedAsync(request.Values, terms, cancellationToken) is { } unknown)
        {
            return unknown;
        }

        // Whoever only carries over an agreement may not have been shown the notes: they stay.
        var values = rights.CanEdit || terms is null ? request.Values : request.Values with { Notes = terms.Notes };
        return await DomainErrors.RunGuardedAsync(async () =>
        {
            if (!Apply(request with { Values = values }, document, terms, me))
            {
                return Result.Success();
            }

            audit.Add(terms is null ? AuditActions.ContractTermsSet : AuditActions.ContractTermsChanged, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || DatabaseErrors.IsUniqueViolation(exception, ContractConfiguration.DocumentIndex))
            {
                // The card, or the document it belongs to, changed at the same moment: the person looks at it again.
                db.DiscardChanges();
                audit.Discard();
                return ContractDesk.Changed();
            }
        });
    }

    /// <summary>
    /// Checks that the user may make this very change.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="document">The document.</param>
    /// <param name="terms">The card, if it was filled in.</param>
    /// <param name="rights">What the user may do.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? Check(SetContractTermsCommand request, Document document, ContractTerms? terms, ContractRights rights)
    {
        if (request.BasisId is { } basis)
        {
            if (!rights.Supplements.Any(s => s.Id == basis))
            {
                return rights.CanEdit
                    ? Error.Validation(Texts.T("Цю додаткову угоду не можна вказати підставою: вона не завершена, не пов'язана з договором або вже врахована."))
                    : ContractDesk.Refuse(document, terms);
            }

            // Whoever only carries over an agreement does not hand the contract to somebody else by it.
            return rights.CanEdit || (request.Values.ResponsibleId == terms?.ResponsibleId && request.Values.UnitId == terms?.UnitId)
                ? null
                : Error.Forbidden(Texts.T("Відповідальну особу й підрозділ договору змінює лише той, хто керує документами."));
        }

        return rights.CanEdit ? null : ContractDesk.Refuse(document, terms);
    }

    /// <summary>
    /// Puts the terms on the card.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="document">The document.</param>
    /// <param name="terms">The card, if it was filled in.</param>
    /// <param name="me">The current user.</param>
    /// <returns>Whether anything changed.</returns>
    private bool Apply(SetContractTermsCommand request, Document document, ContractTerms? terms, Guid me)
    {
        var now = timeProvider.GetUtcNow();
        List<ContractTermChange> changes = [];
        if (terms is null)
        {
            db.ContractTerms.Add(new ContractTerms(document.Id, request.Values, now));
        }
        else
        {
            changes = terms.Change(request.Values, now, me, request.BasisId);
            if (changes.Count == 0)
            {
                return false;
            }
        }

        if (document.IsCompleted)
        {
            db.ContractTermChanges.AddRange(changes);
        }
        else
        {
            // The document is written too, so a sending at the same moment meets the change instead of passing it by.
            document.CorrectTerms();
            db.Entry(document).Property(static d => d.Title).IsModified = true;
        }

        return true;
    }
}
