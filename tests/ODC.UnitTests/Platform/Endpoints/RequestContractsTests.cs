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
using ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Identity.Profile.Commands.UpdateProfile;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.UnitTests.Platform.Endpoints;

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

    [Fact]
    public void A_value_type_that_was_not_sent_is_missing()
    {
        Assert.Equal("Поле «Стан» є обов'язковим.", RequestContracts.Check(new TicketStatusRequestDto(null))?.Message);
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

            Assert.Equal("The “Taxpayer number” field is required.", RequestContracts.Check(new UserSearchRequestDto(" "))?.Message);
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
    /// A request with a nested contract and a list of them.
    /// </summary>
    /// <param name="Main">The nested contract.</param>
    /// <param name="Others">The list.</param>
    public sealed record OuterDto(CommentRequestDto? Main, IReadOnlyList<CommentRequestDto> Others);
}
