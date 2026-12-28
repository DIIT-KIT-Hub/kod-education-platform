using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Commands.AddChatMembers;
using ODC.Modules.Communication.Chats.Commands.MarkChatRead;
using ODC.Modules.Communication.Chats.Commands.PostChatMessage;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.News.Discussion.Dtos;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Dtos;
using ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Documents.Documents.Commands.AddSignature;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Identity.Profile.Commands.UpdateProfile;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.ExportUsers;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Web.UnitTests.Endpoints;

/// <summary>
/// The filter that holds requests to the annotations of their contracts (<see cref="RequestContracts"/>): what it refuses,
/// with which message, and how deep it looks.
/// </summary>
public sealed class RequestContractsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \t ")]
    public void A_missing_text_is_refused_by_the_name_of_its_field(string? body)
    {
        var error = RequestContracts.Check(new CommentRequestDto(body!));

        Assert.NotNull(error);
        Assert.Equal("validation", error.Code);
        Assert.Equal("Поле «Коментар» є обов'язковим.", error.Message);
    }

    [Fact]
    public void A_text_may_be_as_long_as_its_limit_and_no_longer()
    {
        Assert.Null(RequestContracts.Check(new CommentRequestDto(new string('a', NewsComment.BodyMaxLength))));
        Assert.Equal(
            "Поле «Коментар» не може бути довшим за 2000 символів.",
            RequestContracts.Check(new CommentRequestDto(new string('a', NewsComment.BodyMaxLength + 1)))?.Message);
    }

    [Fact]
    public void A_list_is_counted_not_measured()
    {
        Assert.Null(RequestContracts.Check(new ChatMembersRequestDto([Guid.NewGuid()])));
        Assert.Equal("Поле «Учасники» є обов'язковим.", RequestContracts.Check(new ChatMembersRequestDto(null!))?.Message);
        Assert.Equal("Кількість елементів у полі «Учасники» не може бути меншою за 1.", RequestContracts.Check(new ChatMembersRequestDto([]))?.Message);

        var tooMany = Enumerable.Range(0, Chat.MaxMembers + 1).Select(static _ => Guid.NewGuid()).ToList();
        Assert.Equal("Кількість елементів у полі «Учасники» не може бути більшою за 250.", RequestContracts.Check(new ChatMembersRequestDto(tooMany))?.Message);
    }

    /// <summary>
    /// The framework reads any number as an enum, in an address and in a body; the database would refuse it with 500.
    /// </summary>
    [Fact]
    public void A_number_that_names_no_choice_cannot_be_read()
    {
        Assert.Null(RequestContracts.Check(DocumentStatus.Draft));
        Assert.Equal(ApiEndpoints.UnreadableCode, RequestContracts.Check((DocumentStatus)1000)?.Code);
        Assert.Null(RequestContracts.Check(new UserFilterDto { Status = null }));
        Assert.Equal(ApiEndpoints.UnreadableCode, RequestContracts.Check(new UserFilterDto { Status = (UserStatusFilter)99 })?.Code);
    }

    /// <summary>
    /// A list that cannot tell its number of elements is counted (review R4-A02): the annotation itself throws for one, and
    /// the request ended with 500.
    /// </summary>
    [Fact]
    public void A_list_without_a_count_is_counted_too()
    {
        static IEnumerable<int> Numbers(int count)
        {
            for (var i = 0; i < count; i++)
            {
                yield return i;
            }
        }

        Assert.Throws<InvalidCastException>(() => new MaxLengthAttribute(2).IsValid(Numbers(1)));

        Assert.Null(RequestContracts.Check(new CountlessDto(Numbers(1))));
        Assert.Null(RequestContracts.Check(new CountlessDto(Numbers(2))));
        Assert.Null(RequestContracts.Check(new CountlessDto(null)));
        Assert.Equal("Кількість елементів у полі «Учасники» не може бути більшою за 2.", RequestContracts.Check(new CountlessDto(Numbers(3)))?.Message);
        Assert.Equal("Кількість елементів у полі «Учасники» не може бути меншою за 1.", RequestContracts.Check(new CountlessDto(Numbers(0)))?.Message);
    }

    /// <summary>
    /// A length belongs to a text or a list that knows its number of elements, an address and a phone number to a text
    /// (review R4-A02): the contract tests hold every contract to it.
    /// </summary>
    /// <param name="type">The type of a field.</param>
    /// <param name="hasLength">Whether a length fits it.</param>
    /// <param name="isText">Whether an address fits it.</param>
    [Theory]
    [InlineData(typeof(string), true, true)]
    [InlineData(typeof(Guid[]), true, false)]
    [InlineData(typeof(List<Guid>), true, false)]
    [InlineData(typeof(IReadOnlyList<Guid>), true, false)]
    [InlineData(typeof(IReadOnlyCollection<Guid>), true, false)]
    [InlineData(typeof(ICollection<Guid>), true, false)]
    [InlineData(typeof(HashSet<Guid>), true, false)]
    [InlineData(typeof(IEnumerable<Guid>), false, false)]
    [InlineData(typeof(int), false, false)]
    public void An_annotation_fits_only_the_types_it_can_judge(Type type, bool hasLength, bool isText)
    {
        Assert.Equal(hasLength, RequestContracts.Applies(new MaxLengthAttribute(1), type));
        Assert.Equal(hasLength, RequestContracts.Applies(new MinLengthAttribute(1), type));
        Assert.Equal(isText, RequestContracts.Applies(new EmailAddressAttribute(), type));
        Assert.Equal(isText, RequestContracts.Applies(new PhoneAttribute(), type));
        Assert.True(RequestContracts.Applies(new RequiredAttribute(), type));
    }

    /// <summary>
    /// An enum or a flag a request leaves out is missing, never its first value (review R4-A02).
    /// </summary>
    [Fact]
    public void An_enum_that_was_not_sent_is_missing()
    {
        static string? Refusal(object contract) => RequestContracts.Check(contract)?.Message;

        Assert.Equal("Поле «Категорія» є обов'язковим.", Refusal(new NewsRequestDto("a", "b", "c", null!, false, true, false, true)));
        Assert.Null(Refusal(new NewsRequestDto("a", "b", "c", "feature", false, true, false, true)));
        Assert.Equal("Поле «Вид документа» є обов'язковим.", Refusal(new CreateDocumentFormDto { Title = "a", OrganizationUnitId = Guid.NewGuid() }));
        Assert.Equal("Поле «Роль учасника» є обов'язковим.", Refusal(new CreateDocumentFormDto { Title = "a", OrganizationUnitId = Guid.NewGuid(), TypeId = Guid.NewGuid(), Stages = [new() { Participants = [new() { UserId = Guid.NewGuid() }] }] }));
        Assert.Equal("Поле «Вид документа» є обов'язковим.", Refusal(new UpdateDocumentFormDto { Revision = 1, Title = "a", OrganizationUnitId = Guid.NewGuid() }));
        Assert.Equal("Поле «Версія документа» є обов'язковим.", Refusal(new UpdateDocumentFormDto { Title = "a", OrganizationUnitId = Guid.NewGuid(), TypeId = Guid.NewGuid() }));
        Assert.Equal("Поле «Статус» є обов'язковим.", Refusal(new DocumentStatusRequestDto(null)));
        Assert.Equal("Поле «Формат підпису» є обов'язковим.", Refusal(new SignatureUploadFormDto { Packaging = SignaturePackaging.Detached, KeyMedia = KeyMediaType.File }));
        Assert.Equal("Поле «Розміщення підпису» є обов'язковим.", Refusal(new SignedFileFormDto { Format = SignatureFormat.CAdES }));
        Assert.Equal("Поле «Вид ключа» є обов'язковим.", Refusal(new SignatureUploadFormDto { Format = SignatureFormat.CAdES, Packaging = SignaturePackaging.Detached }));
        Assert.Equal("Поле «Формат файлу» є обов'язковим.", Refusal(new UserExportRequestDto("1234567899", null)));
        Assert.Equal("Поле «Статус» є обов'язковим.", Refusal(new UserStatusRequestDto(null)));
        Assert.Null(Refusal(new UserStatusRequestDto(false)));
    }

    /// <summary>
    /// A flag a request leaves out is missing too, never switched off (review R4-B03), in a list of the contract as well.
    /// </summary>
    [Fact]
    public void A_flag_that_was_not_sent_is_missing()
    {
        static string? Refusal(object contract) => RequestContracts.Check(contract)?.Message;

        Assert.Equal("Поле «Закріпити новину» є обов'язковим.", Refusal(new NewsRequestDto("a", "b", "c", "feature", null, true, false, true)));
        Assert.Equal("Поле «Опублікувати» є обов'язковим.", Refusal(new NewsRequestDto("a", "b", "c", "feature", false, null, false, true)));
        Assert.Equal("Поле «Дозволити коментарі» є обов'язковим.", Refusal(new NewsRequestDto("a", "b", "c", "feature", false, true, false, null)));
        Assert.Equal("Поле «Статус» є обов'язковим.", Refusal(new DocumentTypeRequestDto(null, "a", null, 0, null, null, false, null, [], false, false)));
        Assert.Equal("Поле «Обов'язковість поля» є обов'язковим.", Refusal(new DocumentTypeRequestDto(null, "a", null, 0, true, null, false, null, [new("key", "b", DocumentFieldKind.Text, null, null, null)], false, false)));
        Assert.Null(Refusal(new DocumentTypeRequestDto(null, "a", null, 0, false, null, false, null, [new("key", "b", DocumentFieldKind.Text, false, null, null)], false, false)));
    }

    [Fact]
    public void A_value_type_that_was_not_sent_is_missing()
    {
        Assert.Equal("Поле «Статус» є обов'язковим.", RequestContracts.Check(new TicketStatusRequestDto(null))?.Message);
        Assert.Equal("Поле «Ідентифікатор повідомлення» є обов'язковим.", RequestContracts.Check(new SendChatMessageFormDto { Body = "a" })?.Message);
        Assert.Equal("Поле «Категорія» є обов'язковим.", RequestContracts.Check(new SubmitTicketFormDto { Subject = "a", Description = "b" })?.Message);
        Assert.Null(RequestContracts.Check(new SendChatMessageFormDto { ClientId = Guid.NewGuid() }));
    }

    [Fact]
    public void A_number_stays_within_its_range()
    {
        Assert.Null(RequestContracts.Check(new ChatReadRequestDto(0)));
        Assert.StartsWith("Значення поля «Номер повідомлення» має бути від 0 до ", RequestContracts.Check(new ChatReadRequestDto(-1))?.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ivan", "Вкажіть коректну адресу електронної пошти.")]
    [InlineData("a@b@example.com", "Вкажіть коректну адресу електронної пошти.")]
    [InlineData("ivan@example.com", null)]
    [InlineData("ivan@пошта.укр", null)]
    [InlineData(null, null)]
    public void An_address_is_refused_with_the_message_of_the_cabinets_rule(string? email, string? message)
        => Assert.Equal(message, RequestContracts.Check(new ProfileUpdateRequestDto(null, null, null, email, null))?.Message);

    [Theory]
    [InlineData("+380 (44) 123-45-67", null)]
    [InlineData("044.123.45.67", null)]
    [InlineData(null, null)]
    [InlineData("подзвоніть", "Некоректний номер телефону.")]
    public void A_phone_number_is_made_of_digits_and_separators(string? phone, string? message)
        => Assert.Equal(message, RequestContracts.Check(new ProfileUpdateRequestDto(null, null, null, null, phone))?.Message);

    [Fact]
    public void Nested_contracts_and_lists_of_them_are_checked_too()
    {
        var good = new CommentRequestDto("a");

        Assert.Null(RequestContracts.Check(new OuterDto(good, [good, good])));
        Assert.Null(RequestContracts.Check(new OuterDto(null, [])));
        Assert.NotNull(RequestContracts.Check(new OuterDto(new CommentRequestDto(" "), [])));
        Assert.NotNull(RequestContracts.Check(new OuterDto(good, [good, new CommentRequestDto(" ")])));
    }

    /// <summary>
    /// The limit of a token follows what the server issues: the statement's token holds the cabinet's address and the
    /// account's e-mail, and at their longest it passes a thousand characters.
    /// </summary>
    [Fact]
    public void The_longest_token_of_a_taxpayer_number_fits_its_contract()
    {
        var site = "https://" + new string('a', TaxNumberChallenges.MaxSiteLength - "https://".Length);
        var challenges = new TaxNumberChallenges(new EphemeralDataProtectionProvider(), Options.Create(new EmailOptions { SiteUrl = site }), TimeProvider.System);
        var email = new string('a', User.EmailMaxLength - "@example.com".Length) + "@example.com";

        var (token, _) = challenges.Issue(Guid.NewGuid(), "1234567899", email);

        Assert.True(token.Length > 1024);
        Assert.Null(RequestContracts.Check(new ConfirmTaxNumberRequestDto(token, "AAAA")));
        Assert.NotNull(challenges.Read(token));
    }

    [Fact]
    public void Values_without_a_contract_pass()
    {
        Assert.Null(RequestContracts.Check(null));
        Assert.Null(RequestContracts.Check(string.Empty));
        Assert.Null(RequestContracts.Check(42));
        Assert.Null(RequestContracts.Check(Guid.Empty));
        Assert.Null(RequestContracts.Check(new FormFileCollection()));
        Assert.Null(RequestContracts.Check(new List<Guid> { Guid.Empty }));
    }

    [Fact]
    public void The_message_is_in_the_language_of_the_request()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");

            Assert.Equal("The “Taxpayer ID” field is required.", RequestContracts.Check(new UserSearchRequestDto(" "))?.Message);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void Only_the_annotations_with_a_message_are_supported()
    {
        Assert.True(RequestContracts.IsSupported(new RequiredAttribute()));
        Assert.True(RequestContracts.IsSupported(new RangeAttribute(1, 2)));
        Assert.False(RequestContracts.IsSupported(new RegularExpressionAttribute("a")));
        Assert.False(RequestContracts.IsSupported(new CompareAttribute("Other")));
    }

    [Fact]
    public async Task The_filter_answers_400_and_never_calls_the_handler()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var called = 0;
        ValueTask<object?> Next(EndpointFilterInvocationContext context)
        {
            called++;
            return ValueTask.FromResult<object?>("ok");
        }

        static void Handler(Guid id, CommentRequestDto comment, CancellationToken cancellationToken)
        {
        }

        var method = ((Delegate)Handler).Method;
        var filter = RequestContracts.Filter(new EndpointFilterFactoryContext { MethodInfo = method, ApplicationServices = services }, Next);
        var http = new DefaultHttpContext { RequestServices = services };

        var refused = await filter(new DefaultEndpointFilterInvocationContext(http, Guid.NewGuid(), new CommentRequestDto(" "), CancellationToken.None));
        var problem = Assert.IsType<ProblemHttpResult>(refused);
        Assert.Equal(400, problem.StatusCode);
        Assert.Equal("validation", problem.ProblemDetails.Extensions["code"]);
        Assert.Equal(0, called);

        Assert.Equal("ok", await filter(new DefaultEndpointFilterInvocationContext(http, Guid.NewGuid(), new CommentRequestDto("a"), CancellationToken.None)));
        Assert.Equal(1, called);
    }

    /// <summary>
    /// A request with a list that does not tell its number of elements.
    /// </summary>
    /// <param name="Items">The list.</param>
    public sealed record CountlessDto([Display(Name = "Учасники")][MinLength(1)][MaxLength(2)] IEnumerable<int>? Items);

    /// <summary>
    /// A request with a nested contract and a list of them.
    /// </summary>
    /// <param name="Main">The nested contract.</param>
    /// <param name="Others">The list.</param>
    public sealed record OuterDto(CommentRequestDto? Main, IReadOnlyList<CommentRequestDto> Others);
}
