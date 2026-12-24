using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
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
/// Keeps a signature the file signing tool made when its signer chose to keep a copy in the cabinet. The checks that
/// need nothing but the request come first; then the bytes are reserved against both quotas under the lock of the
/// organization's signed files (<see cref="SignedFileQuota"/>: parallel saves cannot pass the quotas together); then,
/// in a turn of the server's lane (<see cref="SignedFileChecks"/>: a bounded number of saves holds files in memory at
/// once), the signature and the files are read once, verified as the signer's (with low priority at the verifier of
/// the national algorithms, so documents go first) and stored; the kept file replaces the reservation in one save.
/// Only a signature the server verified is kept: anything else is refused and leaves nothing behind. The row and its files stand
/// or fall together (review R3-C04): a request cut off before the save keeps nothing, the save itself is not cut off, and
/// one that failed is looked up before its files go (<see cref="SignedFileCleanup"/>).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="taxNumbers">The taxpayer number the signer signs under (confirmed by this account).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="fileStorage">The private file storage.</param>
/// <param name="scan">Looks for malware in the signature and the files.</param>
/// <param name="verifier">Verifies the signature against the signed files.</param>
/// <param name="quota">Reserves the space.</param>
/// <param name="cleanup">Takes back what a save that did not succeed left.</param>
/// <param name="checks">The server's lane of the saves.</param>
/// <param name="options">The signing settings.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SaveSignedFileHandler(
    OrganizationDbContext db,
    SignerTaxNumbers taxNumbers,
    ICurrentUser currentUser,
    IFileStorage fileStorage,
    UploadScan scan,
    ISignatureVerifier verifier,
    SignedFileQuota quota,
    SignedFileCleanup cleanup,
    SignedFileChecks checks,
    IOptions<SigningOptions> options,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<SaveSignedFileCommand, Result<Guid>>
{
    /// <summary>
    /// The storage folder of the signed files.
    /// </summary>
    private const string Category = "signed";

    /// <summary>
    /// How far the signing time in the signature may be from the upload (the browser signed right before it).
    /// </summary>
    private static readonly TimeSpan AllowedClockSkew = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(SaveSignedFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (Refusal(request, options.Value.SignedFiles) is { } refused)
        {
            return refused;
        }

        if (!await db.Members.AnyAsync(m => m.Id == me, cancellationToken))
        {
            return Error.Forbidden();
        }

        // Only a number this account confirmed by a signature of the cabinet's challenge (review R2-V01).
        var taxNumber = await taxNumbers.RequireConfirmedAsync(me, cancellationToken);
        if (!taxNumber.IsSuccess)
        {
            return taxNumber.Error;
        }

        // Only a detached signature (CAdES, XAdES) needs the files beside it.
        var packaging = SignatureChain.PackagingOf(request.Format, request.Packaging);
        var keep = packaging == SignaturePackaging.Detached;
        var size = request.Signature.Length + (keep ? request.Files.Sum(static f => f.Length) : 0);
        var reserved = await quota.ReserveAsync(me, size, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        var reservation = reserved.Value;
        var stored = new List<string>();
        Guid? attempted = null;
        var settled = false;
        try
        {
            // Before the lane: a slow scanner keeps no turn. The files an enveloped signature holds are scanned by themselves
            // too, since a scanner may not look inside it.
            foreach (var upload in request.Files.Prepend(request.Signature))
            {
                if (await scan.RefuseAsync(upload, "signed-file", AuditTrail.Organization, cancellationToken) is { } infected)
                {
                    return infected;
                }
            }

            using var turn = await checks.EnterAsync(cancellationToken);
            if (turn is null)
            {
                return new Error(SigningLane.BusyCode, Texts.T("Сервер зараз перевіряє багато підписів. Спробуйте зберегти файл трохи пізніше."), ErrorType.Unavailable);
            }

            // Each upload is read once: the verifier takes these arrays without copying them, and the storage streams them.
            var signature = await ReadAsync(request.Signature, cancellationToken);
            var data = new List<byte[]>(request.Files.Count);
            foreach (var file in request.Files)
            {
                data.Add(await ReadAsync(file, cancellationToken));
            }

            var names = request.Files.Select(static f => SafeName(f.FileName)).ToList();
            var now = timeProvider.GetUtcNow();
            var verified = await verifier.VerifyAsync(
                new SignatureEvidence(
                    request.Format,
                    data[0],
                    signature,
                    null,
                    now - AllowedClockSkew,
                    now + AllowedClockSkew,
                    now,
                    taxNumber.Value,
                    NationalSignaturePriority.Low,
                    data.Count > 1 ? [.. data.Select(static d => (ReadOnlyMemory<byte>)d)] : null,
                    names,
                    Level: string.IsNullOrWhiteSpace(request.Level) ? null : request.Level.Trim()),
                cancellationToken);
            if (!verified.IsSuccess)
            {
                return verified.Error;
            }

            var signatureBlob = await SaveAsync(signature, stored, cancellationToken);
            var originals = new List<StoredFile>();
            if (keep)
            {
                for (var i = 0; i < data.Count; i++)
                {
                    var blob = await SaveAsync(data[i], stored, cancellationToken);
                    originals.Add(new StoredFile(names[i], "application/octet-stream", blob.Size, blob.Sha256, blob.StorageKey));
                }
            }

            // The level the server found in the signature, never the one the browser named.
            var check = verified.Value;
            var level = check.Level;
            var result = await DomainErrors.RunGuardedAsync<Guid>(async () =>
            {
                var signatureFile = new StoredFile(SignedFileName.For(names[0], request.Format), DocumentService.GetSignatureContentType(request.Format), signatureBlob.Size, signatureBlob.Sha256, signatureBlob.StorageKey);
                var file = new SignedFile(me, request.Format, packaging, level, names, signatureFile, originals, SignedFileVerification.Verified(check.Certificate, check.SignedAt, check.Check), now);

                // A request cut off by now keeps nothing. From here the save goes on to its end: cancelled after the commit it
                // would look failed while its row stands.
                cancellationToken.ThrowIfCancellationRequested();
                db.SignedFiles.Add(file);
                db.SignedFileReservations.Remove(reservation);
                var parameters = level is null ? request.Format.ToString() : $"{request.Format} {level}";
                audit.Add(AuditActions.FilesSigned, nameof(SignedFile), file.Id.ToString(), $"Файлів: {file.FileCount}; {parameters}, {check.Check}");
                attempted = file.Id;
                try
                {
                    await db.SaveChangesAsync(CancellationToken.None);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    settled = true;
                    if (!await cleanup.RevertAsync(reservation, attempted, stored))
                    {
                        audit.Discard();
                        throw;
                    }
                }

                return file.Id;
            });
            settled |= result.IsSuccess;
            return result;
        }
        finally
        {
            if (!settled)
            {
                // A refused or cut off save leaves nothing behind: its files go and its space is given back.
                await cleanup.RevertAsync(reservation, attempted, stored);
            }
        }
    }

    /// <summary>
    /// The refusal of a request that cannot be kept whatever its content: wrong parameters, a format the server cannot
    /// verify, too many or too large files.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? Refusal(SaveSignedFileCommand request, SignedFilesOptions settings)
    {
        var level = string.IsNullOrWhiteSpace(request.Level) ? null : request.Level.Trim();
        if (!Enum.IsDefined(request.Format) || !Enum.IsDefined(request.Packaging) || (level is not null && !SignatureChain.IsLevelOf(request.Format, level)))
        {
            return Error.Validation(Texts.T("Параметри підпису некоректні. Перевірте формат, розміщення й рівень підпису та підпишіть ще раз."));
        }

        if (request.Files.Count is 0 or > SignedFile.MaxOriginals || request.Files.Any(static f => f.Length <= 0))
        {
            return Error.Validation(Texts.T("Перелік підписаних файлів некоректний. Підпишіть файли ще раз."));
        }

        // Several files are signed at once only by XAdES and in an ASiC-E container.
        if (request.Files.Count > 1 && request.Format is not (SignatureFormat.AsicE or SignatureFormat.XAdES))
        {
            return Error.Validation(Texts.T("Кілька файлів підписують у форматі XAdES або в контейнері ASiC-E."), "signed_file_format");
        }

        if (request.Files.Sum(static f => f.Length) > settings.MaxFiles())
        {
            return Error.Validation(Texts.T("Підписані файли завеликі: разом не більше {0} МБ.", settings.MaxFilesMegabytes), "file_too_large");
        }

        return request.Signature.Length is <= 0 || request.Signature.Length > settings.MaxSignature()
            ? Error.Validation(Texts.T("Файл підпису порожній або завеликий. Підпишіть ще раз."))
            : null;
    }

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
    /// Reads an upload whole, once.
    /// </summary>
    /// <param name="upload">The upload.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    private static async Task<byte[]> ReadAsync(FileUpload upload, CancellationToken cancellationToken)
    {
        var bytes = new byte[upload.Length];
        await upload.Content.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }

    /// <summary>
    /// Streams bytes into the storage (encrypted and hashed on the way) and remembers the key, so a failed save removes
    /// them.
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
