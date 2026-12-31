using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Substitution.Commands.EndAbsence;
using ODC.Modules.Documents.Substitution.Commands.RecordAbsence;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Queries.ListAbsences;
using ODC.Modules.Documents.Substitution.Queries.SearchSubstitutes;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.UnitTests.Substitution;

/// <summary>
/// The absences: who records them, who may stand in, and which ones exclude each other.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class AbsenceTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Today in Kyiv time on the clock of the world.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public async Task A_person_records_and_ends_an_absence_of_their_own()
    {
        var id = (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, 5, "Відпустка")).Ok();

        var mine = (await World.As(World.SignerA).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Ok();
        var absence = Assert.Single(mine.Absences);
        Assert.Equal((id, World.SignerA2.Id, "Відпустка", true), (absence.Id, absence.Substitute.Id, absence.Note, absence.IsCurrent));
        var theirs = (await World.As(World.SignerA2).SendAsync(new ListAbsencesQuery(World.SignerA2.Id))).Ok();
        Assert.Null(Assert.Single(theirs.StandsInFor).Note);

        Assert.True((await World.As(World.SignerA).SendAsync(new EndAbsenceCommand(World.SignerA.Id, id))).IsSuccess);
        Assert.Empty((await World.As(World.SignerA).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Ok().Absences);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA).SendAsync(new EndAbsenceCommand(World.SignerA.Id, id))).Failure());
        Assert.Contains(AuditActions.AbsenceRecorded, World.Audit.Actions());
        Assert.Contains(AuditActions.AbsenceEnded, World.Audit.Actions());
    }

    [Fact]
    public async Task Absences_neither_overlap_nor_chain()
    {
        Assert.True((await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 2, 5)).IsSuccess);

        Assert.Equal(AbsenceDesk.OverlapCode, (await RecordAsync(World.SignerA, World.SignerA, World.SignerS, 5, 9)).Error!.Code);
        Assert.Equal(AbsenceDesk.SubstituteAbsentCode, (await RecordAsync(World.AuthorA, World.AuthorA, World.SignerA, 4, 4)).Error!.Code);
        Assert.Equal(AbsenceDesk.SubstituteOfOthersCode, (await RecordAsync(World.SignerA2, World.SignerA2, World.AuthorA, 0, 2)).Error!.Code);

        // The day after is free again, for everybody.
        Assert.True((await RecordAsync(World.SignerA, World.SignerA, World.SignerS, 6, 9)).IsSuccess);
        Assert.True((await RecordAsync(World.SignerA2, World.SignerA2, World.AuthorA, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task The_days_must_make_sense()
    {
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, -1, 3)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 3, 2)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, MemberAbsence.MaxDays)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, MemberAbsence.MaxDays + 1, MemberAbsence.MaxDays + 1)).Failure());
    }

    [Fact]
    public async Task A_substitute_holds_what_the_absent_person_may_be_asked_for()
    {
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.ReaderA, 0, 1)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.OutsiderA, 0, 1)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(World.SignerA, World.SignerA, World.SignerA, 0, 1)).Failure());

        var found = (await World.As(World.SignerA).SendAsync(new SearchSubstitutesQuery(World.SignerA.Id, "Ів"))).Ok();
        Assert.Empty(found);
        Assert.Equal(World.SignerA2.Id, Assert.Single((await World.As(World.SignerA).SendAsync(new SearchSubstitutesQuery(World.SignerA.Id, "Василенко"))).Ok()).Id);

        // A reader is never asked for a signature, so another reader is enough.
        Assert.True((await RecordAsync(World.ReaderA, World.ReaderA, World.UnitViewerHr, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task Only_whoever_manages_the_person_records_for_them_and_never_names_themselves()
    {
        var administrator = Administrator();

        Assert.Equal(ErrorType.NotFound, (await RecordAsync(World.SignerA2, World.SignerA, World.SignerA2, 0, 1)).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.SignerA2).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await RecordAsync(administrator, World.SignerB, World.SignerA2, 0, 1)).Failure());
        Assert.Equal(ErrorType.NotFound, (await RecordAsync(administrator, Guid.NewGuid(), World.SignerA2.Id, 0, 1)).Failure());
        Assert.Equal(ErrorType.Validation, (await RecordAsync(administrator, World.SignerA, administrator, 0, 1)).Failure());
        Assert.True((await RecordAsync(administrator, World.SignerA, World.SignerA2, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task Nobody_records_an_absence_of_a_person_holding_more_than_they_do()
    {
        // Review R2-E02: the registrar manages documents, the administrator of the people does not.
        var administrator = Administrator();

        Assert.Equal(ErrorType.Forbidden, (await RecordAsync(administrator, World.RegistrarA, World.SignerA2, 0, 1)).Failure());

        Assert.False((await World.As(administrator).SendAsync(new ListAbsencesQuery(World.RegistrarA.Id))).Ok().CanRecord);
        Assert.True((await World.As(administrator).SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Ok().CanRecord);
        Assert.True((await World.As(World.RegistrarA).SendAsync(new ListAbsencesQuery(World.RegistrarA.Id))).Ok().CanRecord);
    }

    [Fact]
    public async Task Naming_a_substitute_for_somebody_else_asks_for_the_second_factor_again()
    {
        var administrator = Administrator();
        var command = new RecordAbsenceCommand(World.SignerA.Id, World.SignerA2.Id, Today, Today.AddDays(1), null);
        var services = World.As(administrator);
        ((ScriptedStepUp)services.Get<IStepUp>()).Confirmed = false;

        Assert.Equal(RequiresStepUpAttribute.ErrorCode, (await services.SendAsync(command)).Error!.Code);

        // One's own absence is one's own.
        var own = World.As(World.SignerA);
        ((ScriptedStepUp)own.Get<IStepUp>()).Confirmed = false;
        Assert.True((await own.SendAsync(command)).IsSuccess);
    }

    [Fact]
    public async Task A_guest_has_no_absences_here()
    {
        var guest = World.As(World.SignerA, permissions: OrganizationPermissions.Participant, access: OrganizationAccess.Guest);

        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new ListAbsencesQuery(World.SignerA.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await guest.SendAsync(new RecordAbsenceCommand(World.SignerA.Id, World.SignerA2.Id, Today, Today, null))).Failure());
    }

    [Fact]
    public async Task The_notes_about_an_erased_person_go_and_the_absences_stay()
    {
        var token = TestContext.Current.CancellationToken;
        var own = (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, 1, "Лікарняний")).Ok();
        var stoodIn = (await RecordAsync(World.ReaderA, World.ReaderA, World.SignerA, 10, 11, "Замість мене колега")).Ok();
        var other = (await RecordAsync(World.ReaderA, World.ReaderA, World.UnitViewerHr, 20, 21, "Відпустка")).Ok();

        await new AbsenceTraces().ForgetAsync(World.Db, [World.SignerA.Id], token);
        await World.Db.SaveChangesAsync(token);

        var notes = await World.Db.Set<MemberAbsence>().AsNoTracking().ToDictionaryAsync(static a => a.Id, static a => a.Note, token);
        Assert.Equal((3, "Відпустка"), (notes.Count, notes[other]));
        Assert.Null(notes[own]);
        Assert.Null(notes[stoodIn]);
    }

    [Fact]
    public async Task Two_servers_announce_an_absence_that_begins_once()
    {
        var token = TestContext.Current.CancellationToken;
        var id = (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 1, 5)).Ok();
        var document = await CreateAsync(submit: true, signers: [World.SignerA]);
        World.Clock.Now = World.Clock.Now.AddDays(1);

        await using var firstDb = World.OpenContext();
        await using var secondDb = World.OpenContext();
        DocumentWorld.Session[] servers = [World.As(World.RegistrarA, firstDb), World.As(World.RegistrarA, secondDb)];

        // Somebody holds the absence until both rounds have found it due and wait for it.
        await using var holder = World.OpenContext();
        await using var held = await holder.Database.BeginTransactionAsync(token);
        await holder.Database.ExecuteSqlAsync($"SELECT 1 FROM member_absences WHERE id = {id} FOR UPDATE", token);
        var rounds = servers.Select(server => server.Get<RouteUpkeep>().RunAsync(token)).ToList();
        await Eventually.UntilAsync(async () => await CountWaitingAsync(token) == servers.Length, TimeSpan.FromSeconds(20), "Both rounds wait for the absence");
        await held.CommitAsync(token);

        Assert.Equal(1, (await Task.WhenAll(rounds)).Sum());
        var told = Assert.Single(servers.SelectMany(static server => server.Get<DomainEvents>().TakeIntegrationEvents()).OfType<DocumentSigningProgressed>());
        Assert.Equal((document, DocumentProgressStep.HandedOver), (told.DocumentId, told.Step));

        // The next round has nothing to tell.
        Assert.Equal(0, await servers[0].Get<RouteUpkeep>().RunAsync(token));
        Assert.Empty(servers[0].Get<DomainEvents>().TakeIntegrationEvents());
    }

    [Fact]
    public async Task Nobody_records_an_absence_of_a_person_who_also_works_outside_their_scope()
    {
        // Review R1-F01: the substitute gets the person's documents of the upper organization too, where HR of the subsidiary manages nobody.
        var role = World.World.AddRole("people-s", Permissions.Users.View, Permissions.Users.Manage, Permissions.Documents.View, Permissions.Documents.Create, Permissions.Documents.Sign);
        var administrator = World.Person("people.s@example.com", "Мельник", "Марія", World.World.S, role);
        var both = World.World.AddPerson("both@example.com", (World.World.AHr, World.Clerk, true), (World.World.SDev, World.Clerk, false));

        // Whoever works only in the subsidiary is theirs to record.
        Assert.True((await RecordAsync(administrator, World.SignerS, both, 5, 6)).IsSuccess);

        Assert.False((await World.As(administrator).SendAsync(new ListAbsencesQuery(both.Id))).Ok().CanRecord);
        Assert.False((await RecordAsync(administrator, both, World.SignerS, 0, 1)).IsSuccess);
    }

    [Fact]
    public async Task Nobody_ends_an_absence_they_could_not_record()
    {
        // Review R1-F03: HR took the substitute of somebody above them off and could not record the absence again.
        var administrator = Administrator();
        var id = (await RecordAsync(World.RegistrarA, World.RegistrarA, World.SignerA2, 0, 1)).Ok();

        Assert.Equal(ErrorType.Forbidden, (await World.As(administrator).SendAsync(new EndAbsenceCommand(World.RegistrarA.Id, id))).Failure());
        Assert.Single((await World.As(World.RegistrarA).SendAsync(new ListAbsencesQuery(World.RegistrarA.Id))).Ok().Absences);

        // One's own is always one's own to end, and HR ends what they could record.
        Assert.True((await World.As(World.RegistrarA).SendAsync(new EndAbsenceCommand(World.RegistrarA.Id, id))).IsSuccess);
        var theirs = (await RecordAsync(World.SignerA, World.SignerA, World.SignerA2, 0, 1)).Ok();
        Assert.True((await World.As(administrator).SendAsync(new EndAbsenceCommand(World.SignerA.Id, theirs))).IsSuccess);
    }

    /// <summary>
    /// Counts the sessions of the test database that wait for a lock.
    /// </summary>
    /// <param name="token">The token of the test.</param>
    /// <returns>The number.</returns>
    private Task<int> CountWaitingAsync(CancellationToken token)
        => World.Db.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock'")
            .SingleAsync(token);

    private User Administrator()
    {
        var role = new Role("people", "Кадри", null, isSystem: false);
        role.SetPermissions([Permissions.Users.View, Permissions.Users.Manage, Permissions.Documents.View, Permissions.Documents.Create, Permissions.Documents.Sign]);
        World.World.Master.Roles.Add(role);
        World.World.Master.SaveChanges();
        return World.Person("people.a@example.com", "Мельник", "Марія", World.World.A, role);
    }

    private Task<Result<Guid>> RecordAsync(User actor, User member, User substitute, int from, int to, string? note = null)
        => RecordAsync(actor, member.Id, substitute.Id, from, to, note);

    private Task<Result<Guid>> RecordAsync(User actor, Guid memberId, Guid substituteId, int from, int to, string? note = null)
        => World.As(actor).SendAsync(new RecordAbsenceCommand(memberId, substituteId, Today.AddDays(from), Today.AddDays(to), note));
}
