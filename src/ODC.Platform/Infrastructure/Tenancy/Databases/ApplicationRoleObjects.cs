using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What an application role (an organization's or the master's) left behind in a database, and where it could still leave
/// something (review R2-B01). The role serves the requests and creates nothing, so whatever it owns there was made while it
/// held <c>CREATE</c> by mistake — a database <c>pg_upgrade</c> brought from PostgreSQL 14 or older, another account's
/// grant — by whoever had its password or an injected statement. Taking the right away leaves the object: a function
/// <c>public.lower(citext)</c> or a schema named like the owner is then run by the next migration with the owner's rights.
/// The cabinet drops nothing by itself (the objects may be evidence of an intrusion, or an operator's): it refuses the
/// database, naming the objects and the statements.
/// </summary>
internal static class ApplicationRoleObjects
{
    /// <summary>
    /// How many objects a refusal names; it counts the rest.
    /// </summary>
    private const int MaxNamed = 10;

    /// <summary>
    /// The objects the role <c>@role</c> owns in the connection's database and those all databases share (a database, a
    /// tablespace), as PostgreSQL's own record of owners has them; not the temporary ones of a live session. Three texts:
    /// the first objects, the statements that remove those, how many there are. The statements follow the dependencies
    /// roughly (schemas last) and never cascade. <c>DROP ROUTINE</c> covers functions, procedures and aggregates. A default
    /// privilege is no object to drop: its record goes when the privileges are the built-in ones again.
    /// </summary>
    private const string Owned = """
        WITH owned AS (
            SELECT d.classid, d.objid, o.type, o.identity,
                   CASE WHEN o.type IN ('schema') THEN 4
                        WHEN o.type IN ('type', 'composite type', 'collation') THEN 3
                        WHEN o.type IN ('function', 'procedure', 'sequence') THEN 2
                        WHEN o.type IN ('table', 'operator', 'aggregate') THEN 1
                        ELSE 0 END AS rank
            FROM pg_shdepend d
            JOIN pg_roles r ON r.oid = d.refobjid
            CROSS JOIN LATERAL pg_identify_object(d.classid, d.objid, d.objsubid) o
            WHERE d.refclassid = 'pg_authid'::regclass AND d.deptype = 'o' AND r.rolname = @role::name
              AND d.dbid IN (0, (SELECT oid FROM pg_database WHERE datname = current_database()))
              AND o.identity IS NOT NULL AND coalesce(o.schema, '') !~ '^pg_(temp|toast)'),
        named AS (SELECT * FROM owned ORDER BY rank, type, identity LIMIT @limit),
        described AS (
            SELECT n.rank, n.type, n.identity, CASE
                WHEN n.type IN ('function', 'procedure', 'aggregate') THEN format('DROP ROUTINE IF EXISTS %s;', n.identity)
                WHEN n.type = 'composite type' THEN format('DROP TYPE IF EXISTS %s;', n.identity)
                WHEN n.type = 'foreign-data wrapper' THEN format('DROP FOREIGN DATA WRAPPER IF EXISTS %s;', n.identity)
                WHEN n.type = 'statistics object' THEN format('DROP STATISTICS IF EXISTS %s;', n.identity)
                WHEN n.type IN ('table', 'foreign table', 'view', 'materialized view', 'sequence', 'type', 'schema', 'operator',
                                'operator class', 'operator family', 'collation', 'conversion', 'extension', 'event trigger',
                                'language', 'server', 'text search configuration', 'text search dictionary', 'publication',
                                'subscription', 'property graph') THEN format('DROP %s IF EXISTS %s;', upper(n.type), n.identity)
                WHEN n.type = 'large object' THEN format('SELECT lo_unlink(%s);', n.identity)
                WHEN n.type = 'database' THEN (
                    SELECT format('ALTER DATABASE %I OWNER TO %s;', b.datname, CASE WHEN b.datname = current_database() THEN quote_ident(@owner::text) ELSE 'CURRENT_USER' END)
                    FROM pg_database b WHERE b.oid = n.objid)
                WHEN n.type = 'tablespace' THEN format('ALTER TABLESPACE %s OWNER TO CURRENT_USER;', n.identity)
                WHEN n.type = 'default acl' THEN (
                    SELECT format('ALTER DEFAULT PRIVILEGES FOR ROLE %I%s REVOKE ALL ON %s FROM %s;', @role::text, a.inside, a.kind, a.grantees)
                        || CASE WHEN a.inside = '' THEN format(' ALTER DEFAULT PRIVILEGES FOR ROLE %I GRANT ALL ON %s TO %I%s;', @role::text, a.kind, @role::text,
                                                               CASE WHEN a.kind IN ('FUNCTIONS', 'TYPES') THEN ', PUBLIC' ELSE '' END) ELSE '' END
                    FROM (SELECT CASE WHEN s.oid IS NULL THEN '' ELSE format(' IN SCHEMA %I', s.nspname) END AS inside,
                                 CASE c.defaclobjtype WHEN 'r' THEN 'TABLES' WHEN 'S' THEN 'SEQUENCES' WHEN 'f' THEN 'FUNCTIONS' WHEN 'T' THEN 'TYPES'
                                                      WHEN 'n' THEN 'SCHEMAS' ELSE 'LARGE OBJECTS' END AS kind,
                                 coalesce((SELECT string_agg(DISTINCT CASE WHEN g.grantee = 0 THEN 'PUBLIC' ELSE quote_ident(pg_get_userbyid(g.grantee)::text) END, ', ')
                                           FROM aclexplode(c.defaclacl) g), 'PUBLIC') AS grantees
                          FROM pg_default_acl c LEFT JOIN pg_namespace s ON s.oid = c.defaclnamespace
                          WHERE c.oid = n.objid) a)
                END AS statement
            FROM named n)
        SELECT ARRAY[
            coalesce(string_agg(left(type || ' ' || identity, 200), ', ' ORDER BY rank, type, identity), ''),
            coalesce(string_agg(statement, ' ' ORDER BY rank, type, identity), ''),
            (SELECT count(*) FROM owned)::text]
        FROM described
        """;

    /// <summary>
    /// The schemas beside <c>public</c> (which has a check and a repair of its own) and the temporary ones where the role
    /// <c>@role</c> may create, also through <c>PUBLIC</c>, and the statements that take it back from whoever granted it.
    /// </summary>
    private const string Creatable = """
        SELECT ARRAY[
            coalesce(string_agg(quote_ident(n.nspname::text), ', ' ORDER BY n.nspname), ''),
            coalesce(string_agg(coalesce(
                (SELECT string_agg(DISTINCT format('SET ROLE %I; REVOKE CREATE ON SCHEMA %I FROM %s; RESET ROLE;', pg_get_userbyid(a.grantor), n.nspname,
                                                   CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE quote_ident(pg_get_userbyid(a.grantee)::text) END), ' ')
                 FROM aclexplode(n.nspacl) a
                 WHERE a.privilege_type = 'CREATE' AND CASE WHEN a.grantee = 0 THEN true ELSE pg_has_role(r.oid, a.grantee, 'USAGE') END),
                format('ALTER SCHEMA %I OWNER TO %I;', n.nspname, @owner::text)), ' ' ORDER BY n.nspname), '')]
        FROM pg_namespace n CROSS JOIN pg_roles r
        WHERE r.rolname = @role::name AND n.nspname <> 'public' AND n.nspname !~ '^pg_(temp|toast)'
          AND has_schema_privilege(r.oid, n.oid, 'CREATE')
        """;

    /// <summary>
    /// Refuses a database where the application role owns anything or may create in a schema beside <c>public</c>. It asks
    /// on a connection of its own, closed before it returns: before a migration or a grant runs anything there as the
    /// owner. A role that does not exist yet owns nothing.
    /// </summary>
    /// <param name="connectionString">A connection to the database that reads the catalog (the owner's or the
    /// administration account's).</param>
    /// <param name="role">The application role.</param>
    /// <param name="owner">The role that should own the database.</param>
    /// <param name="ownedOnly">Whether only the objects are looked for, not the right to create (an operator's command
    /// beside servers of another version refuses no privilege: review R5-Z05).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role owns something, or may create in such a schema.</exception>
    public static async Task RefuseAsync(string connectionString, string role, string owner, bool ownedOnly, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, SearchPath = DatabaseOptions.CatalogSearchPath }.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        var owned = await ReadAsync(connection, Owned, role, owner, cancellationToken);
        if (owned[0].Length > 0)
        {
            var remedy = owned[1].Length > 0 ? $" Let a superuser run in that database (in another order when one still needs another): {owned[1]}" : string.Empty;
            throw new InvalidOperationException(
                $"The application role {role} owns objects in the database {connection.Database} ({owned[2]} in all, at most {MaxNamed} named): {owned[0]}. The cabinet creates none as this role: they were made while it could create there, and the owner's next migration could run them with the owner's rights. "
                + $"Look at them first (they may be the trace of an intrusion: docs/INCIDENT-RESPONSE.md), then remove them; do not use REASSIGN OWNED, which makes them the owner's, nor DROP OWNED, which takes the role's privileges too.{remedy} Then start again or resume the organization (docs/DEPLOYMENT.md).");
        }

        if (ownedOnly)
        {
            return;
        }

        var creatable = await ReadAsync(connection, Creatable, role, owner, cancellationToken);
        if (creatable[0].Length > 0)
        {
            throw new InvalidOperationException(
                $"The application role {role} may create objects in the schemas {creatable[0]} of the database {connection.Database}: what it puts there could run as the database's owner. Let a superuser run in that database: {creatable[1]} Then start again or resume the organization (docs/DEPLOYMENT.md).");
        }
    }

    /// <summary>
    /// Runs one of the queries.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The query.</param>
    /// <param name="role">The application role.</param>
    /// <param name="owner">The role that should own the database.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its texts.</returns>
    private static async Task<string[]> ReadAsync(NpgsqlConnection connection, string sql, string role, string owner, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("owner", owner);
        if (sql.Contains("@limit", StringComparison.Ordinal))
        {
            command.Parameters.AddWithValue("limit", MaxNamed);
        }

        return (string[])(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
