using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.SaveSignedFile;

/// <summary>
/// Reads the signature on the server, checks the quotas, stores the files and audits it.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="master">The master database (the signer's taxpayer number).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="verifier">Verifies the signature against the signed file.</param>
/// <param name="options">The signing settings.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SaveSignedFileHandler(
    OrganizationDbContext db,
    MasterDbContext master,
    ICurrentUser currentUser,
    IFileStorage fileStorage,
    ISignatureVerifier verifier,
    IOptions<SigningOptions> options,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<SaveSignedFileCommand, Result<Guid>>
{
    /// <summary>
    /// The most files one signature may cover.
    /// </summary>
    private const int MaxFiles = 50;

    /// <summary>
    /// The storage folder of the signed files.
    /// </summary>
    private const string Category = "signed";

    /// <summary>
    /// How far the signing time in the signature may be from the upload (the browser signed right before it).
    /// </summary>
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The signature levels the signing tool offers.
    /// </summary>
    private static readonly string[] Levels = ["B-B", "B-T", "B-LT", "B-LTA"];

    /// <summary>
    /// The refusals that mean the upload is not a signature of these files at all (or cannot be checked right now: the
    /// server is busy with other PDFs, try again): it is not kept. Any other refusal
    /// (a certificate of someone else, an untrusted or expired one, a format the server cannot check) keeps the file as
    /// not verified, with the reason.
    /// </summary>
    private static readonly string[] Broken = ["signature_unreadable", "signature_invalid", "signature_document_mismatch", "signature_timestamp", DocumentSignatureVerifier.BusyCode];

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(SaveSignedFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var settings = options.Value.SignedFiles;
        var level = string.IsNullOrWhiteSpace(request.Level) ? null : request.Level.Trim();
        if (!Enum.IsDefined(request.Format) || !Enum.IsDefined(request.Packaging) || (level is not null && !Levels.Contains(level, StringComparer.Ordinal)))
        {
            return Error.Validation(Texts.T("Некоректні параметри підпису."));
        }

        if (request.Files.Count is 0 or > MaxFiles || request.Files.Any(static f => f.Length <= 0))
        {
            return Error.Validation(Texts.T("Некоректний перелік підписаних файлів."));
        }

        if (request.Files.Sum(static f => f.Length) > settings.MaxFiles())
        {
            return Error.Validation(Texts.T("Підписані файли завеликі: разом не більше {0} МБ.", settings.MaxFilesMegabytes), "file_too_large");
        }

        if (request.Signature.Length is <= 0 or > FileRules.MaxSignatureSize)
        {
            return Error.Validation(Texts.T("Некоректний розмір файлу підпису."));
        }

        var signer = await db.Members.AsNoTracking()
            .Where(m => m.Id == me)
            .Select(static m => new { m.LastName, m.FirstName, m.MiddleName })
            .FirstOrDefaultAsync(cancellationToken);
        if (signer is null)
        {
            return Error.Forbidden();
        }

        var taxNumber = await master.Users.AsNoTracking().Where(u => u.Id == me).Select(static u => u.TaxNumber).FirstOrDefaultAsync(cancellationToken);

        var keep = request.Packaging == SignaturePackaging.Detached && request.Format is SignatureFormat.CAdES or SignatureFormat.XAdES;
        var size = request.Signature.Length + (keep ? request.Files.Sum(static f => f.Length) : 0);
        if (await QuotaExceededAsync(me, size, settings, cancellationToken) is { } exceeded)
        {
            return exceeded;
        }

        var signed = await ReadAsync(request.Signature.Content, request.Signature.Length, cancellationToken);
        var data = new List<byte[]>(request.Files.Count);
        foreach (var file in request.Files)
        {
            data.Add(await ReadAsync(file.Content, file.Length, cancellationToken));
        }

        var now = timeProvider.GetUtcNow();
        SignedFileVerification verification;
        if (data is [var single])
        {
            var verified = verifier.Verify(new SignatureEvidence(
                request.Format,
                single,
                signed,
                null,
                now - AllowedClockSkew,
                now + AllowedClockSkew,
                now,
                signer.LastName,
                signer.FirstName,
                signer.MiddleName,
                taxNumber));
            if (!verified.IsSuccess && Broken.Contains(verified.Error.Code, StringComparer.Ordinal))
            {
                return verified.Error;
            }

            verification = verified.IsSuccess
                ? SignedFileVerification.Verified(verified.Value.Certificate, verified.Value.SignedAt, verified.Value.Check)
                : SignedFileVerification.NotVerified(verified.Error.Code);
        }
        else
        {
            // A signature of several files (XAdES, ASiC-E) is not verified on the server.
            verification = SignedFileVerification.NotVerified("signature_unverifiable");
        }

        var names = request.Files.Select(static f => SafeName(f.FileName)).ToList();
        var stored = new List<string>();
        try
        {
            var signatureBlob = await SaveAsync(signed, stored, cancellationToken);
            var originals = new List<StoredFile>();
            if (keep)
            {
                for (var i = 0; i < data.Count; i++)
                {
                    var blob = await SaveAsync(data[i], stored, cancellationToken);
                    originals.Add(new StoredFile(names[i], "application/octet-stream", blob.Size, blob.Sha256, blob.StorageKey));
                }
            }

            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var signatureFile = new StoredFile(SignatureFileName(request.Format, names), DocumentService.GetSignatureContentType(request.Format), signatureBlob.Size, signatureBlob.Sha256, signatureBlob.StorageKey);
                var file = new SignedFile(me, request.Format, request.Packaging, level, names, signatureFile, originals, verification, now);
                db.SignedFiles.Add(file);
                var parameters = level is null ? request.Format.ToString() : $"{request.Format} {level}";
                var check = verification.Check is { } by ? by.ToString() : $"не перевірено ({verification.Reason})";
                audit.Add(AuditActions.FilesSigned, nameof(SignedFile), file.Id.ToString(), $"{file.Title}: {parameters}, {check}");
                await db.SaveChangesAsync(cancellationToken);
                return file.Id;
            });
            if (result.IsSuccess)
            {
                stored.Clear();
            }

            return result;
        }
        finally
        {
            // Files of a refused or failed save go away.
            foreach (var key in stored)
            {
                await fileStorage.DeleteAsync(key, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Names the signature file after the signed files (the same rule as the client's <c>signatureFileName</c>).
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="names">The signed file names.</param>
    /// <returns>The name.</returns>
    private static string SignatureFileName(SignatureFormat format, List<string> names)
        => format == SignatureFormat.XAdES && names.Count > 1 ? "signature.xml" : SignedFileName.For(names[0], format);

    /// <summary>
    /// Keeps only the name of a file, without control characters, cut to the longest file name.
    /// </summary>
    /// <param name="name">The name the browser sent.</param>
    /// <returns>The safe name.</returns>
    private static string SafeName(string? name)
    {
        var clean = Path.GetFileName(new string([.. (name ?? string.Empty).Where(static c => !char.IsControl(c))]).Replace('\\', '/').Trim()).Trim();
        if (clean.Length == 0)
        {
            clean = "file";
        }

        return clean.Length > StoredFile.FileNameMaxLength ? clean[..StoredFile.FileNameMaxLength] : clean;
    }

    /// <summary>
    /// Reads an upload whole.
    /// </summary>
    /// <param name="content">The stream.</param>
    /// <param name="length">Its length.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    private static async Task<byte[]> ReadAsync(Stream content, long length, CancellationToken cancellationToken)
    {
        var bytes = new byte[length];
        await content.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }

    /// <summary>
    /// Refuses a save that would take the person or the organization over the quota.
    /// </summary>
    /// <param name="me">The person.</param>
    /// <param name="size">The bytes the save adds.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> QuotaExceededAsync(Guid me, long size, SignedFilesOptions settings, CancellationToken cancellationToken)
    {
        var mine = await db.SignedFiles.AsNoTracking().Where(f => f.OwnerId == me).SumAsync(static f => (long?)f.TotalSize, cancellationToken) ?? 0;
        if (mine + size > settings.PersonQuota())
        {
            return Error.Conflict(
                Texts.T("Місце для Ваших підписаних файлів вичерпано ({0} МБ). Видаліть непотрібні файли й спробуйте ще раз.", settings.PersonQuotaMegabytes),
                "signed_files_quota");
        }

        var all = await db.SignedFiles.AsNoTracking().SumAsync(static f => (long?)f.TotalSize, cancellationToken) ?? 0;
        return all + size > settings.OrganizationQuota()
            ? Error.Conflict(Texts.T("Місце для підписаних файлів організації вичерпано. Зверніться до адміністратора."), "signed_files_quota")
            : null;
    }

    /// <summary>
    /// Stores bytes and remembers the key, so a failed save removes them.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="stored">The keys stored so far.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stored blob.</returns>
    private async Task<StoredBlob> SaveAsync(byte[] bytes, List<string> stored, CancellationToken cancellationToken)
    {
        await using var content = new MemoryStream(bytes, writable: false);
        var blob = await fileStorage.SaveAsync(content, Category, Math.Max(bytes.LongLength, 1), cancellationToken);
        stored.Add(blob.StorageKey);
        return blob;
    }
}
