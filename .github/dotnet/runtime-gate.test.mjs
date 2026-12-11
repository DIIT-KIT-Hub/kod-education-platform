// The self-test of the runtime gate (node --test .github/dotnet/runtime-gate.test.mjs).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { compare, newest, parse, shortfalls } from "./runtime-gate.mjs";

/** A listing of dotnet --list-runtimes with an old and a fixed runtime of 11.0 and an unrelated 10.0. */
const listing = [
    "Microsoft.AspNetCore.App 10.0.15 [/usr/share/dotnet/shared/Microsoft.AspNetCore.App]",
    "Microsoft.AspNetCore.App 11.0.0 [/usr/share/dotnet/shared/Microsoft.AspNetCore.App]",
    "Microsoft.AspNetCore.App 11.0.1 [/usr/share/dotnet/shared/Microsoft.AspNetCore.App]",
    "Microsoft.NETCore.App 10.0.15 [/usr/share/dotnet/shared/Microsoft.NETCore.App]",
    "Microsoft.NETCore.App 11.0.0 [/usr/share/dotnet/shared/Microsoft.NETCore.App]",
    "Microsoft.NETCore.App 11.0.1 [/usr/share/dotnet/shared/Microsoft.NETCore.App]",
].join("\n");

describe("the runtime gate", () => {
    it("compares versions by their numbers", () => {
        assert.ok(compare(parse("11.0.10"), parse("11.0.9")) > 0);
        assert.equal(compare(parse("11.0.1"), parse("11.0.1-rc.1")), 0);
        assert.equal(parse("eleven"), null);
    });

    it("takes the newest runtime of the minimum's major and minor version", () => {
        assert.deepEqual(newest(listing, "Microsoft.NETCore.App", [11, 0, 1]), [11, 0, 1]);
        assert.equal(newest(listing, "Microsoft.NETCore.App", [12, 0, 0]), null);
    });

    it("passes a fixed runtime and names an old or missing one", () => {
        assert.deepEqual(shortfalls(listing, [11, 0, 1]), []);
        const old = listing.split("\n").filter((l) => !l.includes(" 11.0.1 ")).join("\n");
        assert.deepEqual(shortfalls(old, [11, 0, 1]), ["Microsoft.NETCore.App 11.0.0 is older than 11.0.1", "Microsoft.AspNetCore.App 11.0.0 is older than 11.0.1"]);
        assert.deepEqual(shortfalls("", [11, 0, 1]).length, 2);
    });
});
