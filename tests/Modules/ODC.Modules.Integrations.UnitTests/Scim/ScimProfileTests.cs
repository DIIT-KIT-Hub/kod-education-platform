using System.Text.Json;
using ODC.Modules.Integrations.Scim.Protocol.Services;
using ODC.Modules.People.Contracts.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.UnitTests.Scim;

/// <summary>
/// What the cabinet reads of a person in the messages of SCIM: whole resources, the changes in the shapes Entra ID and Okta
/// send them, the filters and the versions.
/// </summary>
public sealed class ScimProfileTests
{
    /// <summary>
    /// The person before a change.
    /// </summary>
    private static readonly ProvisionedProfileDto Current = new("olena.koval@example.com", "Коваль", "Олена", "Іванівна", "+380441234567", "42", true);

    [Fact]
    public void A_whole_person_of_Entra_ID_is_read_with_its_extensions_ignored()
    {
        var read = Read(
            """
            {
              "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User", "urn:ietf:params:scim:schemas:extension:enterprise:2.0:User"],
              "externalId": "7c1f", "userName": "Olena.Koval@Example.com", "active": true, "displayName": "Ignored",
              "emails": [{ "primary": true, "type": "work", "value": "other@example.com" }],
              "meta": { "resourceType": "User" },
              "name": { "formatted": "Ignored", "familyName": "Коваль", "givenName": "Олена" },
              "phoneNumbers": [{ "type": "mobile", "value": "+380500000001" }, { "type": "work", "value": "+380440000002" }],
              "urn:ietf:params:scim:schemas:extension:enterprise:2.0:User": { "department": "HR" }
            }
            """,
            null).Ok();

        Assert.Equal(new ProvisionedProfileDto("olena.koval@example.com", "Коваль", "Олена", null, "+380440000002", "7c1f", true), read);
    }

    [Theory]
    [InlineData("""{ "userName": "a@example.com", "name": { "familyName": "А", "givenName": "Б" } }""", ScimErrors.InvalidSyntax)]
    [InlineData("""{ "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User"], "name": { "familyName": "А", "givenName": "Б" } }""", ScimErrors.InvalidValue)]
    [InlineData("""{ "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User"], "userName": "no-address", "name": { "familyName": "А", "givenName": "Б" } }""", ScimErrors.InvalidValue)]
    [InlineData("""{ "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User"], "userName": "a@example.com", "name": { "familyName": "А" } }""", ScimErrors.InvalidValue)]
    [InlineData("""{ "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User"], "userName": "a@example.com", "active": 1, "name": { "familyName": "А", "givenName": "Б" } }""", ScimErrors.InvalidValue)]
    public void An_incomplete_person_is_refused(string body, string code)
        => Assert.Equal(code, Read(body, null).Error?.Code);

    [Fact]
    public void A_replacement_keeps_the_state_and_the_identifier_it_does_not_name()
    {
        var read = Read(
            """{ "schemas": ["urn:ietf:params:scim:schemas:core:2.0:User"], "id": "x", "userName": "new@example.com", "name": { "familyName": "Коваль", "givenName": "Олена" } }""",
            Current with { IsActive = false }).Ok();

        Assert.Equal(new ProvisionedProfileDto("new@example.com", "Коваль", "Олена", null, null, "42", false), read);
    }

    [Fact]
    public void The_changes_of_Entra_ID_are_applied()
    {
        var changed = Patch(
            """
            { "op": "Replace", "path": "active", "value": "False" },
            { "op": "Add", "path": "name.familyName", "value": "Мельник" },
            { "op": "Replace", "path": "emails[type eq \"work\"].value", "value": "melnyk@example.com" },
            { "op": "Add", "path": "phoneNumbers[type eq \"mobile\"].value", "value": "+380500000003" },
            { "op": "Remove", "path": "phoneNumbers[type eq \"work\"].value" },
            { "op": "Add", "path": "urn:ietf:params:scim:schemas:extension:enterprise:2.0:User:department", "value": "HR" }
            """).Ok();

        Assert.Equal(Current with { IsActive = false, LastName = "Мельник", Email = "melnyk@example.com", PhoneNumber = null }, changed);
    }

    [Fact]
    public void The_changes_of_Okta_without_a_path_are_applied()
        => Assert.Equal(
            Current with { IsActive = false, FirstName = "Оля" },
            Patch("""{ "op": "replace", "value": { "id": "x", "active": false, "name.givenName": "Оля" } }""").Ok());

    [Theory]
    [InlineData("""{ "op": "replace", "path": "id", "value": "x" }""", ScimErrors.Mutability)]
    [InlineData("""{ "op": "remove", "path": "userName" }""", ScimErrors.Mutability)]
    [InlineData("""{ "op": "remove", "path": "name.familyName" }""", ScimErrors.Mutability)]
    [InlineData("""{ "op": "replace", "path": "favourite", "value": "x" }""", ScimErrors.InvalidPath)]
    [InlineData("""{ "op": "replace", "path": "emails[type sw \"w\"].value", "value": "a@example.com" }""", ScimErrors.InvalidPath)]
    [InlineData("""{ "op": "remove" }""", ScimErrors.NoTarget)]
    [InlineData("""{ "op": "move", "path": "active" }""", ScimErrors.InvalidSyntax)]
    [InlineData("""{ "op": "replace", "path": "active", "value": "perhaps" }""", ScimErrors.InvalidValue)]
    [InlineData("", ScimErrors.InvalidSyntax)]
    public void A_change_the_cabinet_cannot_make_is_refused(string operations, string code)
        => Assert.Equal(code, Patch(operations).Error?.Code);

    [Fact]
    public void A_password_in_a_message_is_never_taken()
        => Assert.Equal(Current, Patch("""{ "op": "replace", "path": "password", "value": "Quiet-Lantern-Harbour-58" }""").Ok());

    [Fact]
    public void A_message_has_at_most_a_hundred_changes()
        => Assert.Equal(ScimErrors.InvalidSyntax, Patch(string.Join(',', Enumerable.Repeat("""{ "op": "replace", "path": "active", "value": true }""", ScimPatch.MaxOperations + 1))).Error?.Code);

    [Fact]
    public void Three_filters_are_understood()
    {
        Assert.Equal(new ProvisionedFilterDto(null, null), ScimFilter.Read(null).Ok());
        Assert.Equal(new ProvisionedFilterDto("a@example.com", null), ScimFilter.Read("userName eq \"A@Example.com\"").Ok());
        Assert.Equal(new ProvisionedFilterDto("a@example.com", null), ScimFilter.Read("emails.value EQ \"a@example.com\"").Ok());
        Assert.Equal(new ProvisionedFilterDto(null, "4\"2"), ScimFilter.Read("externalId eq \"4\\\"2\"").Ok());
    }

    [Theory]
    [InlineData("userName sw \"a\"")]
    [InlineData("userName eq a@example.com")]
    [InlineData("userName eq \"a\" or active eq true")]
    [InlineData("password eq \"a\"")]
    public void Another_filter_is_refused(string filter)
        => Assert.Equal(ScimErrors.InvalidFilter, ScimFilter.Read(filter).Error?.Code);

    [Fact]
    public void A_version_is_met_by_its_tag_in_either_form_and_by_the_star()
    {
        Assert.True(ScimVersions.Match(ScimVersions.Tag("abc"), "abc"));
        Assert.True(ScimVersions.Match("\"x\", \"abc\"", "abc"));
        Assert.True(ScimVersions.Match("*", "abc"));
        Assert.False(ScimVersions.Match("W/\"x\"", "abc"));
        Assert.False(ScimVersions.Match(null, "abc"));
    }

    /// <summary>
    /// Reads a whole person.
    /// </summary>
    /// <param name="body">The message.</param>
    /// <param name="current">The person replaced, if any.</param>
    /// <returns>What was read, or the refusal.</returns>
    private static Result<ProvisionedProfileDto> Read(string body, ProvisionedProfileDto? current)
        => ScimDraft.Read(JsonElement.Parse(body), current);

    /// <summary>
    /// Applies changes to the person of the tests.
    /// </summary>
    /// <param name="operations">The operations, separated by commas.</param>
    /// <returns>The person afterwards, or the refusal.</returns>
    private static Result<ProvisionedProfileDto> Patch(string operations)
        => ScimPatch.Apply(JsonElement.Parse($$"""{ "schemas": ["urn:ietf:params:scim:api:messages:2.0:PatchOp"], "Operations": [{{operations}}] }"""), Current);
}
