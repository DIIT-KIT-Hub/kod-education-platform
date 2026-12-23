using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// What the cabinet asks of the PostgreSQL server and its tools (audit findings DB-03 and DB-07): the releases with the
/// security fixes, tools not older than the server, and a connection of the tools protected like the cabinet's own.
/// </summary>
public sealed class PostgresServerTests
{
    [Theory]
    [InlineData("16.0", null, "16.16")]
    [InlineData("16.15", null, "16.16")]
    [InlineData("16.16", null, null)]
    [InlineData("17.11", null, "17.12")]
    [InlineData("17.12", null, null)]
    [InlineData("18.6", null, "18.7")]
    [InlineData("18.7", null, null)]
    [InlineData("19.0", null, null)]
    [InlineData("19.1", null, null)]
    [InlineData("20.0", null, null)]
    [InlineData("18.7", "18.8", "18.8")]
    [InlineData("18.6", "18.1", "18.7")]
    [InlineData("19.0", "18.8", null)]
    [InlineData("20.0", "20.1", "20.1")]
    public void A_release_without_the_known_fixes_is_named_with_the_one_to_install(string version, string? configured, string? wanted)
    {
        var warning = PostgresReleases.WarningOf("PostgreSQL server", Version.Parse(version), configured);

        if (wanted is null)
        {
            Assert.Null(warning);
        }
        else
        {
            Assert.Contains($"version {version}, older than {wanted},", warning, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("pg_dump (PostgreSQL) 18.7", "18.7")]
    [InlineData("pg_dump (PostgreSQL) 16.16 (Ubuntu 16.16-1.pgdg24.04+1)", "16.16")]
    [InlineData("pg_restore (PostgreSQL) 19beta1", "19.0")]
    [InlineData("something else 18.7", null)]
    [InlineData("", null)]
    public void The_version_of_a_tool_is_read_from_its_answer(string output, string? version)
        => Assert.Equal(version, PostgresReleases.OfTool(output)?.ToString());

    [Fact]
    public void A_tool_of_an_older_major_release_than_the_server_is_refused()
    {
        var server = new Version(19, 0);

        Assert.Contains("PostgreSQL 18, the server of 19", PostgresReleases.ToolRefusalOf("pg_dump", new Version(18, 7), server), StringComparison.Ordinal);
        Assert.Null(PostgresReleases.ToolRefusalOf("pg_dump", new Version(19, 0), server));
        Assert.Null(PostgresReleases.ToolRefusalOf("pg_dump", new Version(19, 0), new Version(16, 16)));
    }

    [Fact]
    public void The_tools_verify_the_server_as_the_cabinet_does()
    {
        // DB-07: the tools had the mode without the root certificate, so verify-full made every backup fail.
        var connection = new NpgsqlConnectionStringBuilder("Host=db.example.gov.ua;SSL Mode=VerifyFull;Root Certificate=/etc/odc/pg-ca.pem;Channel Binding=Require");

        var environment = DatabaseTransport.ToolEnvironment(connection, static _ => null);

        Assert.Equal(("verify-full", "/etc/odc/pg-ca.pem", "require"), (environment["PGSSLMODE"], environment["PGSSLROOTCERT"], environment["PGCHANNELBINDING"]));
        Assert.False(environment.ContainsKey("PGSSLCERT"));
        Assert.False(environment.ContainsKey("PGSSLNEGOTIATION"));

        connection.SslNegotiation = SslNegotiation.Direct;
        Assert.Equal("direct", DatabaseTransport.ToolEnvironment(connection, static _ => null)["PGSSLNEGOTIATION"]);
    }

    [Fact]
    public void The_tools_take_the_certificates_npgsql_takes_from_the_environment_or_the_system()
    {
        var connection = new NpgsqlConnectionStringBuilder("Host=db.example.gov.ua;SSL Mode=VerifyFull");

        Assert.Equal("system", DatabaseTransport.ToolEnvironment(connection, static _ => null)["PGSSLROOTCERT"]);
        Assert.Equal("/run/ca.pem", DatabaseTransport.ToolEnvironment(connection, static name => name == "PGSSLROOTCERT" ? "/run/ca.pem" : null)["PGSSLROOTCERT"]);
        Assert.False(DatabaseTransport.ToolEnvironment(new NpgsqlConnectionStringBuilder("Host=localhost"), static _ => null).ContainsKey("PGSSLROOTCERT"));
    }
}
