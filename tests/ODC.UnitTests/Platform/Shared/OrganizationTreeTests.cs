using ODC.Platform.Shared.Access;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The unit tree of an organization: descendants, the path from the root and the organization a unit belongs to.
/// </summary>
public sealed class OrganizationTreeTests
{
    [Fact]
    public void Descendants_include_every_level()
    {
        Guid root = Guid.NewGuid(), department = Guid.NewGuid(), division = Guid.NewGuid(), other = Guid.NewGuid();
        (Guid, Guid?)[] links = [(root, null), (department, root), (division, department), (other, null)];

        var scope = OrganizationTree.WithDescendants(links, [department]);

        Assert.Equivalent(new[] { department, division }, scope, strict: true);
    }

    [Fact]
    public void Path_goes_from_the_root()
    {
        Guid root = Guid.NewGuid(), department = Guid.NewGuid(), division = Guid.NewGuid();
        var parents = new Dictionary<Guid, Guid?> { [root] = null, [department] = root, [division] = department };

        Assert.Equal([root, department, division], OrganizationTree.PathTo(parents, division));
    }

    [Fact]
    public void Organization_of_a_unit_is_the_nearest_organization_above_it()
    {
        Guid holding = Guid.NewGuid(), subsidiary = Guid.NewGuid(), division = Guid.NewGuid(), office = Guid.NewGuid();
        var parents = new Dictionary<Guid, Guid?> { [holding] = null, [office] = holding, [subsidiary] = holding, [division] = subsidiary };
        var organizations = new HashSet<Guid> { holding, subsidiary };

        Assert.Equal(subsidiary, OrganizationTree.OrganizationOf(parents, organizations, division));
        Assert.Equal(subsidiary, OrganizationTree.OrganizationOf(parents, organizations, subsidiary));
        Assert.Equal(holding, OrganizationTree.OrganizationOf(parents, organizations, office));
    }

    [Fact]
    public void Organization_falls_back_to_the_top_level_unit()
    {
        Guid top = Guid.NewGuid(), division = Guid.NewGuid();
        var parents = new Dictionary<Guid, Guid?> { [top] = null, [division] = top };

        Assert.Equal(top, OrganizationTree.OrganizationOf(parents, new HashSet<Guid>(), division));
    }
}
