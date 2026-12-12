import { describe, expect, it } from "vitest";
import { databaseOf, parseConnection, testConnection, withDatabaseSuffix } from "./connection-string.mjs";

describe("connection strings of the scripts", () => {
    it("reads the database of the string CI passes (the key has an s in it)", () => {
        // The first version removed the letter s from every key (/s+/ instead of /\s+/): Database became databae and CI
        // refused its own connection string.
        expect(databaseOf("Host=localhost;Port=5432;Database=odc_e2e;Username=odc;Password=odc-ci-only")).toBe("odc_e2e");
    });

    it("reads every spelling of the database and ignores case and spaces in keys", () => {
        expect(databaseOf("Host=h;DATABASE=a_e2e")).toBe("a_e2e");
        expect(databaseOf("Host=h;Db=b_e2e")).toBe("b_e2e");
        expect(databaseOf("Host=h;Port=5432")).toBeUndefined();
    });

    it("keeps the keys with s and white space the psql environment needs", () => {
        const settings = parseConnection("Host=db;User ID=me;Password=a=b;c;Server Compatibility Mode=x");
        expect(settings.userid).toBe("me");
        expect(settings.password).toBe("a=b");
        expect(settings.servercompatibilitymode).toBe("x");
        expect(settings.host).toBe("db");
    });

    it("adds the suffix to the database only", () => {
        expect(withDatabaseSuffix("Host=h;Database=odc;Password=odc", "_e2e")).toBe("Host=h;Database=odc_e2e;Password=odc");
        expect(withDatabaseSuffix("Host=h; db = odc ;Password=x", "_e2e")).toBe("Host=h; db =odc_e2e;Password=x");
        expect(withDatabaseSuffix("Host=h;Password=x", "_e2e")).toBeUndefined();
    });

    it("takes the administration account to the master's database of the tests when the secrets have one", () => {
        const secrets = {
            "ConnectionStrings:Database": "Host=h;Port=5432;Database=odc;Username=odc;Password=owner",
            "ConnectionStrings:Administration": "Host=h;Port=5432;Database=postgres;Username=odc_admin;Password=a=b",
        };
        const connection = testConnection(secrets, "_e2e");
        expect(databaseOf(connection)).toBe("odc_e2e");
        expect(parseConnection(connection).username).toBe("odc_admin");
        expect(parseConnection(connection).password).toBe("a=b");
    });

    it("keeps the master's account without an administration account and needs a database", () => {
        const connection = testConnection({ "ConnectionStrings:Database": "Host=h;DB=odc;Username=me" }, "_e2e");
        expect(databaseOf(connection)).toBe("odc_e2e");
        expect(parseConnection(connection).username).toBe("me");
        expect(testConnection({ "ConnectionStrings:Database": "Host=h;Username=me" }, "_e2e")).toBeUndefined();
        expect(testConnection({}, "_e2e")).toBeUndefined();
    });
});
