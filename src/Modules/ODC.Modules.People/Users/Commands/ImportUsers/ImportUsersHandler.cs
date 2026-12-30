using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// Validates every row, then creates and updates the accounts in one transaction and sends the invitations. An account the
/// import unblocks while it awaits activation is called to it by the save that unblocks it (review R1-A01). The lock of the
/// platform's administrators is taken only when the file changes one of them, and only for the decision and the saves
/// (review R2-C03): reading and checking a large file keeps no other change of rights waiting. An import that works
/// without the lock asks again whether anybody it changes administers the platform by now — as the last statement of the
/// transaction of the accounts, which is rolled back whole then, and once more before the positions are written (review
/// R2-D05); the operator's <c>grant-administrator</c> gives the account a new concurrency stamp besides, so the save of
/// an account read before it fails.
/// </summary>
/// <remarks>
/// The loading service runs it in the background (<see cref="UserImportJob"/>), for the file was looked at for malware as it was
/// taken, and twice when a process died: accounts that are already as the file has them are left alone, and those an
/// earlier run created without finishing are finished (<see cref="UnfinishedAccounts"/>). A trial run goes the way of the real one up to
/// the first save; what it cannot foresee is what only a save decides — an address or a right somebody takes meanwhile and
/// the validators of the identity store.
/// </remarks>
/// <param name="db">The master database (accounts, roles).</param>
/// <param name="organization">The organization's database (units).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="identity">The identity store.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="spreadsheet">Reads the file.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="addresses">What a typed address tells of the accounts elsewhere (audit finding TEN-05).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="administrators">The rule that somebody can always administer the platform.</param>
/// <param name="context">The organization of the request.</param>
/// <param name="standings">Closes the live connections of the blocked accounts once the import is committed.</param>
/// <param name="unfinished">The accounts whose positions or invitations are still to come.</param>
internal sealed class ImportUsersHandler(
    MasterDbContext db,
    OrganizationDbContext organization,
    ICurrentUser currentUser,
    IIdentityService identity,
    IAccessScope accessScope,
    IUserSpreadsheet spreadsheet,
    UserDirectory directory,
    AccountAddresses addresses,
    IAuditLogger audit,
    PlatformAdministrators administrators,
    OrganizationContext context,
    SignInStandings standings,
    UnfinishedAccounts unfinished) : IRequestHandler<ImportUsersCommand, Result<UserImportReportDto>>
{
    /// <summary>
    /// Maximum size of the spreadsheet (5 MB).
    /// </summary>
    public const long MaxImportSize = 5L * 1024 * 1024;

    /// <inheritdoc />
    public async Task<Result<UserImportReportDto>> HandleAsync(ImportUsersCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var file = request.File;
        if (file.Length > MaxImportSize)
        {
            return Error.Validation(Texts.T("Файл імпорту не може бути більшим за 5 МБ."));
        }

        var format = UserDirectory.DetectFormat(file.FileName);
        if (format is null)
        {
            return Error.Validation(Texts.T("Підтримуються файли .xlsx та .csv."));
        }

        var read = await spreadsheet.ReadAsync(file.Content, file.Length, format.Value, cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var rows = read.Value;
        if (rows.Count == 0)
        {
            return Error.Validation(Texts.T("Файл не містить жодного рядка з даними."));
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Import, cancellationToken);
        if (await addresses.CheckLimitAsync(scope, cancellationToken) is { } spent)
        {
            return spent;
        }

        var units = await organization.OrganizationUnits.AsNoTracking().Select(static u => new { u.Id, u.Code }).ToDictionaryAsync(static u => u.Code, static u => u.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var roles = await db.Roles.AsNoTracking().Include(static r => r.Permissions).ToDictionaryAsync(static r => r.Code, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var errors = new List<ImportRowErrorDto>();
        var plans = new List<UserImportPlan>();

        foreach (var group in rows.GroupBy(static r => r.Email.Trim().ToLowerInvariant()))
        {
            var first = group.First();
            var email = EmailAddress.Normalize(first.Email);
            if (email is null)
            {
                errors.Add(new ImportRowErrorDto(first.RowNumber, first.Email, EmailAddress.HasForeignMailbox(first.Email) ? EmailAddress.Refusal(first.Email) : Texts.T("Некоректна електронна пошта.")));
                continue;
            }

            if (string.IsNullOrWhiteSpace(first.LastName) || string.IsNullOrWhiteSpace(first.FirstName))
            {
                errors.Add(new ImportRowErrorDto(first.RowNumber, email, Texts.T("Прізвище та ім'я є обов'язковими.")));
                continue;
            }

            // The taxpayer number: one per person, valid, empty keeps the stored one.
            var typed = group.Select(static r => r.TaxNumber?.Trim()).Where(static n => !string.IsNullOrEmpty(n)).Distinct(StringComparer.Ordinal).ToList();
            if (typed.Count > 1)
            {
                errors.Add(new ImportRowErrorDto(first.RowNumber, email, Texts.T("У рядках з однаковою електронною поштою вказано різні РНОКПП.")));
                continue;
            }

            if (!TryReadStatus(group, email, errors, out var isActive))
            {
                continue;
            }

            var plan = new UserImportPlan(
                first.RowNumber,
                email,
                first.LastName,
                first.FirstName,
                OptionalCell.Of(first.MiddleName),
                OptionalCell.Of(first.PhoneNumber),
                [],
                group.Any(static r => !string.IsNullOrWhiteSpace(r.UnitCode) || !string.IsNullOrWhiteSpace(r.RoleCode)),
                isActive,
                typed.FirstOrDefault());

            // The rules of the domain — the lengths, the number — are asked before anything is saved, of a trial run too, and
            // each broken one is a mistake of its row, not of the whole file.
            try
            {
                plan = plan with { TaxNumber = plan.Create().TaxNumber };
            }
            catch (DomainException exception)
            {
                errors.Add(new ImportRowErrorDto(first.RowNumber, email, exception.Message));
                continue;
            }

            foreach (var row in group.Where(static r => !string.IsNullOrWhiteSpace(r.UnitCode) || !string.IsNullOrWhiteSpace(r.RoleCode)))
            {
                if (!units.TryGetValue(row.UnitCode?.Trim() ?? string.Empty, out var unitId))
                {
                    errors.Add(new ImportRowErrorDto(row.RowNumber, email, Texts.T("Підрозділ із кодом «{0}» не знайдено.", row.UnitCode)));
                    continue;
                }

                if (!scope.Contains(unitId))
                {
                    errors.Add(new ImportRowErrorDto(row.RowNumber, email, Texts.T("Підрозділ «{0}» належить організації, якою Ви не керуєте: імпорт призначає посади лише у Ваших організаціях.", row.UnitCode)));
                    continue;
                }

                if (!roles.TryGetValue(row.RoleCode?.Trim() ?? string.Empty, out var role))
                {
                    errors.Add(new ImportRowErrorDto(row.RowNumber, email, Texts.T("Роль із кодом «{0}» не знайдено.", row.RoleCode)));
                    continue;
                }

                if (!await directory.CanAssignAsync(role, unitId, cancellationToken))
                {
                    errors.Add(new ImportRowErrorDto(row.RowNumber, email, Texts.T("Ви не можете призначати роль «{0}».", Texts.T(role.Name))));
                    continue;
                }

                try
                {
                    _ = new StaffPosition(Guid.Empty, unitId, role.Id, row.PositionTitle, isPrimary: false);
                }
                catch (DomainException exception)
                {
                    errors.Add(new ImportRowErrorDto(row.RowNumber, email, exception.Message));
                    continue;
                }

                plan.Positions.Add(new PositionInputDto(unitId, role.Id, row.PositionTitle, plan.Positions.Count == 0));
            }

            plans.Add(plan);
        }

        var emails = plans.Select(static p => p.Email.ToUpperInvariant()).ToList();
        var existing = await db.Users
            .Where(u => emails.Contains(u.NormalizedEmail!))
            .ToDictionaryAsync(static u => u.Email!, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var existingUnits = await directory.GetPositionUnitsAsync([.. existing.Values.Select(static u => u.Id)], cancellationToken);
        var elsewhere = await directory.GetAccountsElsewhereAsync([.. existing.Values.Select(static u => u.Id)], scope, cancellationToken);

        // The hierarchy rule counts what an account holds in every organization it works in, as the editor does: an
        // account that works elsewhere is refused below unless the importer administers every organization, and such an
        // importer may still lack a permission (an individual denial), so its permissions elsewhere are read too
        // (review R2-N03) — for all of them in one pass, one read per organization (review R2-Q06). The rest hold
        // permissions only here, read in one go for all rows.
        var permissionsOf = (await directory.GetPermissionsHereAsync([.. existing.Values.Select(static u => u.Id)], cancellationToken))
            .ToDictionary(static p => p.Key, static p => (IEnumerable<string>)p.Value);
        var workingElsewhere = await directory.GetAccountsWorkingElsewhereAsync([.. existing.Values.Select(static u => u.Id)], cancellationToken);
        foreach (var (id, held) in await directory.GetPermissionsEverywhereAsync(workingElsewhere, cancellationToken))
        {
            permissionsOf[id] = held;
        }

        // Nested organizations share this database: what a position grants must be the importer's where that position is
        // (review R2-C01).
        var beyond = await directory.GetAccountsHoldingMoreAsync([.. existing.Values.Select(static u => u.Id)], scope, cancellationToken);

        // A taxpayer number names one person: never two rows of the file, never another account the importer may see.
        // The accounts of other organizations are not revealed (review R2-Q01): a trial import must not tell which
        // numbers the platform knows; the owner who confirms a number with their key keeps it (User.ConfirmedTaxNumberIndex).
        // A row that repeats the number its account holds changes nothing and is not checked (review R2-V03) — but only
        // when the importer may see that number (review R2-W01): for an account of another organization the shortcut made
        // the report depend on its stored number, so a trial import told whether a guess was right. Such a row is checked
        // like a change, and only the numbers of accounts the importer may see decide its answer.
        var numberVisible = await directory.GetAccountsWithVisibleTaxNumberAsync([.. existing.Values.Select(static u => u.Id)], scope, cancellationToken);
        var changing = plans.Where(p => p.TaxNumber is not null && !(existing.TryGetValue(p.Email, out var holder) && numberVisible.Contains(holder.Id) && string.Equals(holder.TaxNumber, p.TaxNumber, StringComparison.Ordinal))).ToList();
        var numbers = changing.Select(static p => p.TaxNumber!).Distinct(StringComparer.Ordinal).ToList();
        var holders = await directory.FindVisibleTaxNumberHoldersAsync(numbers, scope, cancellationToken);

        // One error per row: a row that repeats an earlier row's number is told that, not also that an account holds it.
        var repeatedRows = new HashSet<int>();
        foreach (var repeated in plans.Where(static p => p.TaxNumber is not null).GroupBy(static p => p.TaxNumber!, StringComparer.Ordinal).Where(static g => g.Count() > 1))
        {
            foreach (var plan in repeated.Skip(1))
            {
                repeatedRows.Add(plan.Row);
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, Texts.T("Цей РНОКПП уже вказано в іншому рядку файлу.")));
            }
        }

        foreach (var plan in changing.Where(p => !repeatedRows.Contains(p.Row)))
        {
            // A platform administrator is told which account holds the number (review R2-V03).
            var holder = holders.Where(h => h.TaxNumber == plan.TaxNumber && !string.Equals(h.Email, plan.Email, StringComparison.OrdinalIgnoreCase)).Select(static h => h.Email).FirstOrDefault();
            if (holder is not null)
            {
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, UserDirectory.TaxNumberTaken(scope, holder).Message));
            }
        }

        // The accounts of the file the importer sees nowhere among their people (audit finding TEN-05): the report treats
        // their addresses like new ones and says only that they cannot be used. Those an earlier run of this very person
        // created here and did not finish are no strangers: they are this import's own.
        var begun = await unfinished.FindAsync(existing.Values, cancellationToken);
        var hidden = existing.Values
            .Where(u => !begun.Contains(u.Id) && !scope.IsCabinetWide && !scope.Overlaps(existingUnits.GetValueOrDefault(u.Id) ?? []))
            .Select(static u => u.Id)
            .ToHashSet();
        var unavailable = 0;
        foreach (var plan in plans)
        {
            var user = existing.GetValueOrDefault(plan.Email);
            var isWithoutPosition = user is not null && begun.Contains(user.Id) && !existingUnits.ContainsKey(user.Id);
            if ((user is null || isWithoutPosition || hidden.Contains(user.Id)) && !scope.IsCabinetWide && !plan.HasPositionRows)
            {
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, Texts.T("Вкажіть код підрозділу й код ролі: обліковий запис без посад бачить лише адміністратор усіх організацій.")));
                continue;
            }

            if (user is null)
            {
                continue;
            }

            if (hidden.Contains(user.Id))
            {
                unavailable++;
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, Texts.T(AccountAddresses.UnavailableMessage)));
                continue;
            }

            // Import replaces the personal data and positions, so it may change only accounts that belong entirely to
            // the importer's organizations.
            if ((!isWithoutPosition && !scope.Covers(existingUnits.GetValueOrDefault(user.Id) ?? [])) || elsewhere.Contains(user.Id))
            {
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, Texts.T("Обліковий запис із цією поштою вже існує й має посади в організаціях, якими Ви не керуєте, тому імпорт не може його змінювати.")));
                continue;
            }

            // The importer's own row would replace their own positions without the checks of the others (review R2-N03).
            if (user.Id == currentUser.Id)
            {
                errors.Add(new ImportRowErrorDto(
                    plan.Row,
                    plan.Email,
                    plan.IsActive ?? true
                        ? Texts.T("Імпорт не змінює Ваш власний обліковий запис: змініть його посади в редакторі користувача.")
                        : Texts.T("Ви не можете заблокувати власний обліковий запис.")));
                continue;
            }

            // The same hierarchy rule as for manual editing: only accounts whose permissions the importer also has.
            if (beyond.Contains(user.Id) || permissionsOf[user.Id].Any(p => !currentUser.Has(p)))
            {
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, Texts.T("Цей обліковий запис має більше прав, ніж Ви, тому імпорт не може його змінювати.")));
                continue;
            }

            if (user.IsAnonymized)
            {
                errors.Add(new ImportRowErrorDto(plan.Row, plan.Email, Texts.T("Цей обліковий запис знеособлено: його дані стерто, і ним більше не користуються. Якщо людина повернулася, створіть для неї новий обліковий запис.")));
            }
        }

        if (unavailable > 0
            && await addresses.RefuseAsync(unavailable, request.DryRun ? "Перевірка файлу імпорту" : "Імпорт користувачів", cancellationToken) is { } passed)
        {
            return passed;
        }

        // What the accounts are already is left alone. Only an account whose every value the importer may see is ever called
        // the same: a refused row, and a number typed for an account whose number they may not see, count as a change
        // whatever is stored, or a trial run would tell whether a guess was right (review R2-W01).
        var titled = await WithHeldTitlesAsync(plans, existing, cancellationToken);
        var refusedRows = errors.Select(static e => e.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var typedNumbers = changing.Select(static p => p.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toCreate = plans.Count(p => IsNew(existing.GetValueOrDefault(p.Email)));
        var unchanged = titled
            .Where(p => p.IsSame && !IsNew(existing.GetValueOrDefault(p.Plan.Email)) && !refusedRows.Contains(p.Plan.Email) && !typedNumbers.Contains(p.Plan.Email))
            .Select(static p => p.Plan.Email)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var toUpdate = plans.Count - toCreate - unchanged.Count;
        if (errors.Count > 0)
        {
            return Report(applied: false);
        }

        plans = [.. titled.Where(p => !unchanged.Contains(p.Plan.Email)).Select(static p => p.Plan)];
        if (plans.Count == 0)
        {
            return Report(applied: !request.DryRun);
        }

        // The import replaces positions and blocks accounts, a platform administrator's too: such a change is decided and
        // saved under the rule's lock (audit finding TEN-03). What the file changes is whole in itself — the positions
        // after it, whoever is blocked —, and the rule reads the rest from the databases under the lock, so the lock is
        // needed from here only, and only when the file touches somebody who administers the platform (review R2-C03).
        var change = ChangeOf(plans, existing);
        var touched = change.People.Keys.Union(change.Barred).ToList();
        var takes = await AnyAdministersAsync(touched, cancellationToken);
        await using var hold = takes ? await administrators.HoldAsync(cancellationToken) : null;
        if (takes && hold is null)
        {
            // A trial changes nobody: while another change of rights is under way, only this one check is left to the import.
            if (request.DryRun)
            {
                return Report(applied: false);
            }

            return PlatformAdministrators.Busy();
        }

        if (hold is not null && await hold.CheckAsync(change, cancellationToken) is { IsSuccess: false } last)
        {
            return last.Error;
        }

        if (request.DryRun)
        {
            return Report(applied: false);
        }

        // An unchanged account is neither saved nor read again.
        emails = [.. plans.Select(static p => p.Email.ToUpperInvariant())];
        foreach (var email in unchanged)
        {
            existing.Remove(email);
        }

        try
        {
            var assigned = new List<(User User, IReadOnlyList<PositionInputDto> Positions)>();
            var attempt = 0;
            var called = 0;
            var ended = new List<Guid>();
            var invited = await db.InTransactionAsync<List<User>>(
                async ct =>
                {
                    // A retry of the execution strategy starts again from the database: the accounts of the failed
                    // attempt were rolled back, so they are forgotten and the existing ones read again.
                    if (attempt++ > 0)
                    {
                        directory.DiscardNotices();
                        db.DiscardChanges();
                        var reloaded = await db.Users
                            .Where(u => emails.Contains(u.NormalizedEmail!))
                            .ToDictionaryAsync(static u => u.Email!, StringComparer.OrdinalIgnoreCase, ct);

                        // An account created meanwhile was not checked above: the import is refused, not guessed.
                        if (reloaded.Count != existing.Count || reloaded.Keys.Any(email => !existing.ContainsKey(email)))
                        {
                            throw new DomainException(Texts.T("Облікові записи щойно змінилися: імпортуйте файл ще раз."));
                        }

                        // The accounts are read anew, so their concurrency stamps no longer show a right given meanwhile.
                        if (hold is null)
                        {
                            await EnsureNobodyAdministersAsync(touched, ct);
                        }

                        existing = reloaded;
                    }

                    assigned.Clear();
                    ended.Clear();
                    called = 0;
                    var issued = new List<User>();
                    foreach (var plan in plans)
                    {
                        if (existing.TryGetValue(plan.Email, out var user))
                        {
                            plan.WriteTo(user);
                            if (plan.Positions.Count > 0)
                            {
                                assigned.Add((user, plan.Positions));
                            }

                            // A file that says nothing of the status keeps it: a blocked account stays blocked.
                            var isActive = plan.IsActive ?? user.IsActive;
                            var blocked = user.IsActive && !isActive;
                            var unblocked = !user.IsActive && isActive;
                            user.SetActive(isActive);

                            // A blocked account loses its sessions by the save that blocks it, as with manual blocking: a
                            // new security stamp. This server's standings are told only after the commit (review R1-C05).
                            if (blocked)
                            {
                                user.SecurityStamp = Guid.NewGuid().ToString();
                                ended.Add(user.Id);
                            }

                            // Unblocked while it awaits activation: told by the save that unblocks it, as in the card
                            // (review R1-A01). Counted whether or not the cabinet sends e-mail (review R1-B03): without
                            // it the report tells the administrator to call these people themselves.
                            // One an earlier run created gets its first invitation below.
                            if (unblocked && user.AwaitsActivation && !begun.Contains(user.Id))
                            {
                                called++;
                                _ = directory.QueueActivationCall(user);
                            }

                            var updated = await identity.UpdateAsync(user);
                            if (!updated.IsSuccess)
                            {
                                throw new DomainException($"{plan.Email}: {updated.Error.Message}");
                            }

                            if (begun.Contains(user.Id))
                            {
                                issued.Add(user);
                            }
                        }
                        else
                        {
                            var created = plan.Create();
                            assigned.Add((created, plan.Positions));
                            var result = await identity.CreateAsync(created);
                            if (!result.IsSuccess)
                            {
                                throw new DomainException($"{plan.Email}: {result.Error.Message}");
                            }

                            unfinished.Add(created);
                            issued.Add(created);
                        }
                    }

                    await db.SaveChangesAsync(ct);

                    // The saves above took the whole transaction, not an instant: an account the file blocks, or whose
                    // positions it replaces, may have been made an administrator since the import decided to work
                    // without the lock (the operator's grant-administrator, another administrator's change). Asked
                    // again as the last statement before the commit, so such an import is rolled back whole and blocks
                    // nobody (review R2-D05).
                    if (hold is null)
                    {
                        await EnsureNobodyAdministersAsync(touched, ct);
                    }

                    return issued;
                },
                cancellationToken);

            // Only now have the sign-ins ended: a refused or failed import closes nobody's connections (review R1-C05).
            foreach (var id in ended)
            {
                standings.StampChanged(id, null);
            }

            // Positions live in the organization's database: they are written once the accounts are committed, with the
            // audit entry. Should this fail, the accounts this import created are taken back (an administrator of this
            // organization could not reach them again: an account without a position here is outside their scope); the
            // accounts that existed keep their new data, and importing the same file again completes them.
            audit.Add(AuditActions.UsersImported, null, null, $"Імпорт «{file.FileName}»: створено {toCreate}, оновлено {toUpdate}, без змін {unchanged.Count}", AuditTrail.Organization);
            try
            {
                // The members are read before the last look at the rights (review R2-D05): a position given before it
                // refuses the import, and one given after it is a row this unit of work never read, which its save
                // therefore leaves in place.
                var members = new List<(Member Member, IReadOnlyList<PositionInputDto> Positions)>(assigned.Count);
                foreach (var (user, positions) in assigned)
                {
                    members.Add((await directory.GetMemberAsync(user, cancellationToken), positions));
                }

                if (hold is null)
                {
                    await EnsureNobodyAdministersAsync([.. change.People.Keys], cancellationToken);
                }

                foreach (var (member, positions) in members)
                {
                    member.SetPositions(positions.Select(static p => (p.UnitId, p.RoleId, p.Title, p.IsPrimary!.Value)));
                }

                await directory.SaveMembersAsync(cancellationToken);
            }
            catch (Exception) when (invited.Count > 0)
            {
                await TakeBackAsync(invited);
                throw;
            }

            // Everything is saved: the other changes of rights need not wait for the invitations.
            if (hold is not null)
            {
                await hold.ReleaseAsync();
            }

            // The invitations go only once everything they speak of is saved, in the save that forgets what was unfinished: a
            // process that dies before it leaves the marks, and the import run again sends them.
            await unfinished.FinishAsync(invited, cancellationToken);

            // The invitations of the new accounts and the calls to the accounts unblocked are told apart (review R1-B03):
            // an import that only unblocked people created nobody, and without e-mail it wrote to nobody.
            return Report(applied: true, directory.CanSendEmail ? invited.Count(static u => u.IsActive) : 0, called);
        }
        catch (DomainException exception)
        {
            directory.DiscardNotices();
            audit.Discard();
            return Error.Validation(exception.Message);
        }

        // Whether the report counts an account as new: one that does not exist, one of which the importer may only learn that its
        // address cannot be used, and one this import began earlier.
        bool IsNew(User? user) => user is null || hidden.Contains(user.Id) || begun.Contains(user.Id);

        UserImportReportDto Report(bool applied, int invitations = 0, int calls = 0)
            => new(rows.Count, toCreate, toUpdate, unchanged.Count, applied, [.. errors.OrderBy(static e => e.Row)], invitations, calls, directory.CanSendEmail);
    }

    /// <summary>
    /// Reads the status of a person from their rows: every filled cell is one of the known words, and all say the same.
    /// </summary>
    /// <param name="rows">The rows of the person.</param>
    /// <param name="email">Their address.</param>
    /// <param name="errors">Takes the mistake, if there is one.</param>
    /// <param name="isActive">Whether the account works; <see langword="null"/> when no row says.</param>
    /// <returns>Whether the status is readable.</returns>
    private static bool TryReadStatus(IEnumerable<UserSheetRow> rows, string email, List<ImportRowErrorDto> errors, out bool? isActive)
    {
        isActive = null;
        foreach (var row in rows)
        {
            if (!UserStatusWords.TryRead(row.Status, out var status))
            {
                errors.Add(new ImportRowErrorDto(row.RowNumber, email, Texts.T("Невідомий статус «{0}». Впишіть «активний» або «заблокований» чи залиште клітинку порожньою.", row.Status)));
                return false;
            }

            if (isActive is not null && status is not null && status != isActive)
            {
                errors.Add(new ImportRowErrorDto(row.RowNumber, email, Texts.T("У рядках з однаковою електронною поштою вказано різні статуси.")));
                return false;
            }

            isActive ??= status;
        }

        return true;
    }

    /// <summary>
    /// Puts the positions of the file over those the people hold, and compares the people of the file with their accounts.
    /// </summary>
    /// <param name="plans">The rows of the file.</param>
    /// <param name="existing">The accounts that exist by their addresses.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Every row with whether its account is the same already, its number aside.</returns>
    private async Task<List<(UserImportPlan Plan, bool IsSame)>> WithHeldTitlesAsync(List<UserImportPlan> plans, Dictionary<string, User> existing, CancellationToken cancellationToken)
    {
        var ids = existing.Values.Select(static u => u.Id).ToList();
        var held = (await organization.StaffPositions.AsNoTracking().Where(p => ids.Contains(p.UserId)).ToListAsync(cancellationToken)).ToLookup(static p => p.UserId);
        return plans.ConvertAll(plan =>
        {
            if (!existing.TryGetValue(plan.Email, out var user))
            {
                return (plan.Over([]), false);
            }

            List<StaffPosition> positions = [.. held[user.Id]];
            var titled = plan.Over(positions);
            return (titled, titled.MatchesPerson(user) && titled.MatchesPositions(positions));
        });
    }

    /// <summary>
    /// Whether any of the accounts administers the platform now, in any organization: read from the databases, never from
    /// what the import read while it checked the file.
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether one does.</returns>
    private async Task<bool> AnyAdministersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => ids.Count > 0
            && (await directory.GetPermissionsEverywhereAsync(ids, cancellationToken)).Values.Any(static held => held.Contains(Permissions.Administration.AllOrganizations));

    /// <summary>
    /// Refuses an import that began without the lock of the platform's administrators when one of the accounts it still
    /// changes was made an administrator meanwhile: they may be the only one left by now.
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="DomainException">One of them administers the platform now.</exception>
    private async Task EnsureNobodyAdministersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        if (await AnyAdministersAsync(ids, cancellationToken))
        {
            throw new DomainException(Texts.T("Облікові записи щойно змінилися: імпортуйте файл ще раз."));
        }
    }

    /// <summary>
    /// What the import takes from the accounts that exist: their positions here are replaced by those of the file (the
    /// individual permissions stay), and the blocked ones cannot sign in.
    /// </summary>
    /// <param name="plans">The rows of the file.</param>
    /// <param name="existing">The accounts that exist by their addresses.</param>
    /// <returns>The change.</returns>
    private AdministratorsChange ChangeOf(List<UserImportPlan> plans, Dictionary<string, User> existing)
    {
        var people = new Dictionary<Guid, StaffAfterChange>();
        var barred = new HashSet<Guid>();
        foreach (var plan in plans)
        {
            if (!existing.TryGetValue(plan.Email, out var user))
            {
                continue;
            }

            if (plan.Positions.Count > 0)
            {
                people[user.Id] = new StaffAfterChange([.. plan.Positions.Select(static p => p.RoleId)]);
            }

            if (plan.IsActive is false)
            {
                barred.Add(user.Id);
            }
        }

        return new AdministratorsChange { Organization = context.Require().Id, People = people, Barred = barred };
    }

    /// <summary>
    /// Removes the accounts an import created when their positions could not be written: never activated, never invited
    /// and without positions, nothing refers to them yet. Only those the organization's database shows without a position
    /// go (a failure after its save keeps the positions, and the start brings the memberships in line); when it cannot be
    /// read, they stay for a platform administrator. Runs to its end even if the request was cancelled.
    /// </summary>
    /// <param name="created">The accounts the import created.</param>
    /// <returns>A task.</returns>
    private async Task TakeBackAsync(List<User> created)
    {
        try
        {
            var placed = await directory.GetPositionUnitsAsync([.. created.Select(static u => u.Id)], CancellationToken.None);
            db.Users.RemoveRange(created.Where(u => !placed.ContainsKey(u.Id)));
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The original failure is what the request reports; the accounts stay as they are.
            db.DiscardChanges();
        }
    }
}
