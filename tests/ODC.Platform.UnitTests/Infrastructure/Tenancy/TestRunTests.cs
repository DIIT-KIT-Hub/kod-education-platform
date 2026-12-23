namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// What the end of a test run may drop from the developer's server: the databases and roles of the tests, never the
/// cabinet's or another project's.
/// </summary>
public sealed class TestRunTests
{
    [Theory]
    [InlineData("odc_tests_0", true)]
    [InlineData("odc_tests_12_org", true)]
    [InlineData("odc_tests_12_org_fund_1f2e3d4c$rst", true)]
    [InlineData("odc_it_cae5bb83200a4504b908d6213567e0a8", true)]
    [InlineData("odc_it_cae5bb83200a4504b908d6213567e0a8_org_fund", true)]
    [InlineData("odc_it_cae5bb83200a4504b908d6213567e0a8_org_fund$rst", true)]
    [InlineData("odc_it_cae5bb83200a4504b908d6213567e0a8_org_fund$old", true)]
    [InlineData("odc_t_m_1f2e3d", true)]
    [InlineData("odc_t_master_org_1f2e3d$old", true)]
    [InlineData("odc_t_master_org_1f2e3d$new", false)]
    [InlineData("odc_org_fund$old", false)]
    [InlineData("odc", false)]
    [InlineData("odc_org_org", false)]
    [InlineData("odc_org_tests_0", false)]
    [InlineData("odc_it_department", false)]
    [InlineData("odc_e2e", false)]
    [InlineData("odc_e2e_org_fund", false)]
    [InlineData("knowledge_tests_0", false)]
    [InlineData("odc_tests_0\"; DROP DATABASE odc; --", false)]
    [InlineData("postgres", false)]
    public void Only_the_databases_of_the_tests_are_dropped(string name, bool dropped)
        => Assert.Equal(dropped, TestRun.OwnsDatabase(name));

    [Theory]
    [InlineData("odc_it_cae5bb83200a4504b908d6213567e0a8_app", true)]
    [InlineData("odc_it_cae5bb83200a4504b908d6213567e0a8_org_fund_owner", true)]
    [InlineData("odc_t_mowner_1f2e3d", true)]
    [InlineData("odc_tests_writer_cae5bb83200a4504b908d6213567e0a8", true)]
    [InlineData("odc", false)]
    [InlineData("odc_admin", false)]
    [InlineData("odc_app", false)]
    [InlineData("odc_org_org_owner", false)]
    [InlineData("odc_e2e_app", false)]
    [InlineData("postgres", false)]
    public void Only_the_roles_of_the_tests_are_dropped(string name, bool dropped)
        => Assert.Equal(dropped, TestRun.OwnsRole(name));
}
