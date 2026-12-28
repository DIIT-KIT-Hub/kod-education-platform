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
/// <remarks>
/// Refused is what a statement of the owner could run or meet: a function, an operator, a type, a table, a schema.
/// A large object and a default privilege are only warned of (review R2-D02): the role needs no right at all to make
/// either (<c>SELECT lo_create(0)</c>, <c>ALTER DEFAULT PRIVILEGES</c>), so a refusal let any session of it — an injected
/// statement — stop the next start and every operator's command, and neither can run: a large object is data nothing
/// of the cabinet reads, a default privilege of the role concerns only what the role itself creates, which is nothing.
/// What another account than the application role owns is not refused either (review R2-D03): the master legitimately
/// holds tables of other accounts (the log's, an operator's). What a bare name could reach of them in the schema
/// <c>public</c> — a function, an operator, a type — is named in a warning.
/// </remarks>
internal static partial class ApplicationRoleObjects
{
    /// <summary>
    /// How many objects a refusal or a warning names; it counts the rest.
    /// </summary>
    private const int MaxNamed = 10;

    /// <summary>
    /// What the advised statements begin with (review R2-D01): a superuser runs them in a database where the role may
    /// have planted something, and with <c>public</c> on the path a function <c>public.lo_unlink(integer)</c> fits the
    /// call <c>lo_unlink(16400)</c> better than the system's own, which takes an <c>oid</c>. With the system's schema
    /// alone no bare name finds anything of anybody's.
    /// </summary>
    private const string StatementsStart = "SET search_path = pg_catalog;";

    /// <summary>
    /// What the advised statements end with: the session's own search path again.
    /// </summary>
    private const string StatementsEnd = "RESET search_path;";

    /// <summary>
    /// The objects the role <c>@role</c> owns in the connection's database and those all databases share (a database, a
    /// tablespace), as PostgreSQL's own record of owners has them; not the temporary ones of a live session. With
    /// <c>@inert</c> the large objects and default privileges, which nothing runs, else all the others. Three texts: the
    /// first objects, the statements that remove those, how many there are. The objects are named with what runs first
    /// (review R2-D01: ten harmless ones must not keep a function off the list); the statements follow the dependencies
    /// roughly (schemas last) and never cascade, and name every function with its schema (<c>pg_catalog.lo_unlink</c>).
    /// <c>DROP ROUTINE</c> covers functions, procedures and aggregates. A default privilege is no object to drop: its
    /// record goes when the privileges are the built-in ones again.
    /// </summary>
    private const string Owned = """
        WITH owned AS (
            SELECT d.classid, d.objid, o.type, o.identity,
                   CASE WHEN o.type IN ('schema') THEN 4
                        WHEN o.type IN ('type', 'composite type', 'collation') THEN 3
                        WHEN o.type IN ('function', 'procedure', 'sequence') THEN 2
                        WHEN o.type IN ('table', 'operator', 'aggregate') THEN 1
                        ELSE 0 END AS rank,
                   CASE WHEN o.type IN ('function', 'procedure', 'aggregate', 'operator', 'operator class', 'operator family') THEN 0
                        WHEN o.type IN ('schema', 'type', 'composite type') THEN 1
                        WHEN o.type = 'large object' THEN 3
                        ELSE 2 END AS shown
            FROM pg_shdepend d
            JOIN pg_roles r ON r.oid = d.refobjid
            CROSS JOIN LATERAL pg_identify_object(d.classid, d.objid, d.objsubid) o
            WHERE d.refclassid = 'pg_authid'::regclass AND d.deptype = 'o' AND r.rolname = @role::name
              AND d.dbid IN (0, (SELECT oid FROM pg_database WHERE datname = current_database()))
              AND o.identity IS NOT NULL AND coalesce(o.schema, '') !~ '^pg_(temp|toast)'
              AND (o.type IN ('large object', 'default acl')) = @inert),
        named AS (SELECT * FROM owned ORDER BY shown, rank, type, identity LIMIT @limit),
        described AS (
            SELECT n.shown, n.rank, n.type, n.identity, CASE
                WHEN n.type IN ('function', 'procedure', 'aggregate') THEN format('DROP ROUTINE IF EXISTS %s;', n.identity)
                WHEN n.type = 'composite type' THEN format('DROP TYPE IF EXISTS %s;', n.identity)
                WHEN n.type = 'foreign-data wrapper' THEN format('DROP FOREIGN DATA WRAPPER IF EXISTS %s;', n.identity)
                WHEN n.type = 'statistics object' THEN format('DROP STATISTICS IF EXISTS %s;', n.identity)
                WHEN n.type IN ('table', 'foreign table', 'view', 'materialized view', 'sequence', 'type', 'schema', 'operator',
                                'operator class', 'operator family', 'collation', 'conversion', 'extension', 'event trigger',
                                'language', 'server', 'text search configuration', 'text search dictionary', 'publication',
                                'subscription', 'property graph') THEN format('DROP %s IF EXISTS %s;', upper(n.type), n.identity)
                WHEN n.type = 'large object' THEN format('SELECT pg_catalog.lo_unlink(%s);', n.identity)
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
            coalesce(string_agg(left(type || ' ' || identity, 200), ', ' ORDER BY shown, rank, type, identity), ''),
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
    /// What a bare name of the owner's statements could reach in the schema <c>public</c> of the connection's database —
    /// functions, procedures, aggregates, operators with their classes and families, types, collations and conversions —
    /// and belongs to another account than the application role <c>@role</c> (refused above), the owner <c>@owner</c>, the
    /// database's owner, a superuser (whose objects of the server's setup have no record of an owner at all) or a role
    /// of the server's own (<c>pg_…</c>), an extension's objects left out (review R2-D03). Two texts: the first objects
    /// with their owners, how many there are. The row type of a table and an array type have no owner of their own here,
    /// so a table of another account (the log's) names nothing.
    /// </summary>
    private const string OfOthers = """
        WITH others AS (
            SELECT r.rolname::text AS holder, o.type, o.identity
            FROM pg_shdepend d
            JOIN pg_roles r ON r.oid = d.refobjid
            CROSS JOIN LATERAL pg_identify_object(d.classid, d.objid, d.objsubid) o
            WHERE d.refclassid = 'pg_authid'::regclass AND d.deptype = 'o'
              AND d.dbid = (SELECT oid FROM pg_database WHERE datname = current_database())
              AND d.classid IN ('pg_proc'::regclass, 'pg_operator'::regclass, 'pg_opclass'::regclass, 'pg_opfamily'::regclass,
                                'pg_type'::regclass, 'pg_collation'::regclass, 'pg_conversion'::regclass)
              AND o.identity IS NOT NULL AND o.schema = 'public'
              AND NOT r.rolsuper AND r.rolname !~ '^pg_' AND r.rolname NOT IN (@role::name, @owner::name)
              AND r.oid <> (SELECT datdba FROM pg_database WHERE datname = current_database())
              AND NOT EXISTS (SELECT 1 FROM pg_depend e WHERE e.classid = d.classid AND e.objid = d.objid AND e.deptype = 'e'))
        SELECT ARRAY[
            coalesce((SELECT string_agg(left(n.type || ' ' || n.identity || ' of ' || n.holder, 200), ', ' ORDER BY n.type, n.identity)
                      FROM (SELECT * FROM others ORDER BY type, identity LIMIT @limit) n), ''),
            (SELECT count(*) FROM others)::text]
        """;

    /// <summary>
    /// Refuses a database where the application role owns anything a statement of the owner could run or meet, or may
    /// create in a schema beside <c>public</c>. It asks on a connection of its own, closed before it returns: before a
    /// migration or a grant runs anything there as the owner. A role that does not exist yet owns nothing. What the role
    /// owns and nothing runs (a large object, a default privilege: review R2-D02) and what other accounts put within
    /// the reach of a bare name (review R2-D03) are warnings, written before any refusal.
    /// </summary>
    /// <param name="connectionString">A connection to the database that reads the catalog (the owner's or the
    /// administration account's).</param>
    /// <param name="role">The application role.</param>
    /// <param name="owner">The role that should own the database.</param>
    /// <param name="ownedOnly">Whether only the objects are looked for, not the right to create (an operator's command
    /// beside servers of another version refuses no privilege: review R5-Z05).</param>
    /// <param name="logger">Where the warnings go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">The role owns something that could run, or may create in such a schema.</exception>
    public static async Task RefuseAsync(string connectionString, string role, string owner, bool ownedOnly, ILogger logger, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, SearchPath = DatabaseOptions.CatalogSearchPath }.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        var inert = await ReadAsync(connection, Owned, role, owner, inert: true, cancellationToken);
        if (inert[0].Length > 0)
        {
            LogInertObjects(logger, role, connection.Database, inert[2], MaxNamed, inert[0], StatementsOf(inert[1]));
        }

        var others = await ReadAsync(connection, OfOthers, role, owner, inert: false, cancellationToken);
        if (others[0].Length > 0)
        {
            LogObjectsOfOthers(logger, connection.Database, others[1], MaxNamed, others[0], owner, role);
        }

        var owned = await ReadAsync(connection, Owned, role, owner, inert: false, cancellationToken);
        if (owned[0].Length > 0)
        {
            var remedy = owned[1].Length > 0 ? $" Let a superuser run in that database (in another order when one still needs another): {StatementsOf(owned[1])}" : string.Empty;
            throw new InvalidOperationException(
                $"The application role {role} owns objects in the database {connection.Database} ({owned[2]} in all, at most {MaxNamed} named): {owned[0]}. The cabinet creates none as this role: they were made while it could create there, and the owner's next migration could run them with the owner's rights. "
                + $"Look at them first (they may be the trace of an intrusion: docs/INCIDENT-RESPONSE.md), then remove them; do not use REASSIGN OWNED, which makes them the owner's, nor DROP OWNED, which takes the role's privileges too.{remedy} Then start again or resume the organization (docs/DEPLOYMENT.md).");
        }

        if (ownedOnly)
        {
            return;
        }

        var creatable = await ReadAsync(connection, Creatable, role, owner, inert: false, cancellationToken);
        if (creatable[0].Length > 0)
        {
            throw new InvalidOperationException(
                $"The application role {role} may create objects in the schemas {creatable[0]} of the database {connection.Database}: what it puts there could run as the database's owner. Let a superuser run in that database: {creatable[1]} Then start again or resume the organization (docs/DEPLOYMENT.md).");
        }
    }

    /// <summary>
    /// The statements as a superuser may run them where the role planted something (review R2-D01): with the system's
    /// schema alone on the path, which the last one gives back.
    /// </summary>
    /// <param name="statements">The statements that remove the objects.</param>
    /// <returns>The statements to advise.</returns>
    private static string StatementsOf(string statements)
        => statements.Length > 0 ? $"{StatementsStart} {statements} {StatementsEnd}" : string.Empty;

    /// <summary>
    /// Runs one of the queries.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="sql">The query.</param>
    /// <param name="role">The application role.</param>
    /// <param name="owner">The role that should own the database.</param>
    /// <param name="inert">Whether the query of the owned objects reads those nothing runs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its texts.</returns>
    private static async Task<string[]> ReadAsync(NpgsqlConnection connection, string sql, string role, string owner, bool inert, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("owner", owner);
        if (sql.Contains("@limit", StringComparison.Ordinal))
        {
            command.Parameters.AddWithValue("limit", MaxNamed);
        }

        if (sql.Contains("@inert", StringComparison.Ordinal))
        {
            command.Parameters.AddWithValue("inert", inert);
        }

        return (string[])(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// Logs what the application role owns and nothing runs (review R2-D02).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="role">The application role.</param>
    /// <param name="database">The database.</param>
    /// <param name="count">How many there are.</param>
    /// <param name="named">How many are named at most.</param>
    /// <param name="objects">The first of them.</param>
    /// <param name="statements">The statements that remove those.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The application role {Role} owns large objects or default privileges in the database {Database} ({Count} in all, at most {Named} named): {Objects}. Nothing runs them, so the database is served, but the cabinet makes none as this role: a session of the role left them, perhaps an injected statement. Look at them first (docs/INCIDENT-RESPONSE.md), then let a superuser run in that database: {Statements}")]
    private static partial void LogInertObjects(ILogger logger, string role, string database, string count, int named, string objects, string statements);

    /// <summary>
    /// Logs what other accounts own within the reach of a bare name (review R2-D03).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="database">The database.</param>
    /// <param name="count">How many there are.</param>
    /// <param name="named">How many are named at most.</param>
    /// <param name="objects">The first of them, each with its owner.</param>
    /// <param name="owner">The role that should own the database.</param>
    /// <param name="role">The application role.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The schema public of the database {Database} holds functions, operators or types of other accounts ({Count} in all, at most {Named} named): {Objects}. The cabinet refuses only what its application role {Role} owns; a statement of the owner {Owner} that names none of them still runs the one that fits its call best, with the owner's rights. Make sure each is yours and is meant to be there, and drop or move the others (docs/DEPLOYMENT.md)")]
    private static partial void LogObjectsOfOthers(ILogger logger, string database, string count, int named, string objects, string owner, string role);
}
