// Self-test of the bill of materials. Run: node --test .github/release/sbom.test.mjs
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { billOf, iitComponents, nugetComponents } from "./sbom.mjs";

const deps = {
    libraries: {
        "ODC.Web/1.0.0": { type: "project", sha512: "" },
        "MailKit/5.1.1": { type: "package", sha512: "sha512-AAAA" },
    },
};
const npm = {
    components: [{ type: "library", name: "react", version: "19.0.0", "bom-ref": "pkg:npm/react@19.0.0" }],
    dependencies: [
        { ref: "pkg:npm/react@19.0.0", dependsOn: [] },
        { ref: "pkg:npm/odc-client@1.0.0", dependsOn: ["pkg:npm/react@19.0.0"] },
    ],
};
const iit = { "linux-x64": { "libosi.so": "AB12" }, browser: { "euscp.js": "cd34" } };
const parts = { version: "1.0.0", commit: "c0", deps, npm, iit, groups: ["linux-x64", "browser"] };

test("the server's packages are named, its own projects are not", () => {
    const [component, ...rest] = nugetComponents(deps);
    assert.equal(rest.length, 0);
    assert.equal(component.purl, "pkg:nuget/MailKit@5.1.1");
    assert.deepEqual(component.properties, [{ name: "nuget:contentHash", value: "sha512-AAAA" }]);
});

test("the bill holds the packages of both sides and the IIT files with their hashes", () => {
    const bill = billOf(parts);
    assert.equal(bill.bomFormat, "CycloneDX");
    // actions/attest takes a CycloneDX file only with a serial number.
    assert.match(bill.serialNumber, /^urn:uuid:[0-9a-f]{8}-[0-9a-f]{4}-8[0-9a-f]{3}-a[0-9a-f]{3}-[0-9a-f]{12}$/u);
    assert.equal(billOf(parts).serialNumber, bill.serialNumber);
    assert.deepEqual(bill.components.map((c) => c["bom-ref"]), [
        "pkg:nuget/MailKit@5.1.1",
        "pkg:npm/react@19.0.0",
        "iit:linux-x64/libosi.so",
        "iit:browser/euscp.js",
    ]);
    assert.deepEqual(bill.components[2].hashes, [{ alg: "SHA-256", content: "ab12" }]);
    // A dependency only between components the bill names.
    assert.deepEqual(bill.dependencies.map((d) => d.ref), ["pkg:npm/react@19.0.0"]);
});

test("an empty side is a mistake, never a short bill", () => {
    assert.throws(() => billOf({ ...parts, deps: { libraries: {} } }), /no NuGet or no npm/u);
    assert.throws(() => billOf({ ...parts, npm: { components: [] } }), /no NuGet or no npm/u);
    assert.throws(() => billOf({ ...parts, iit: { browser: iit.browser } }), /no group "linux-x64"/u);
});

test("the repository's own manifest has the groups that ship", () => {
    const manifest = JSON.parse(readFileSync(new URL("../../src/ODC.Web/Native/iit/manifest.json", import.meta.url), "utf8"));
    const files = iitComponents(manifest, ["linux-x64", "browser"]);
    assert.ok(files.length > 10);
    assert.ok(files.every((file) => /^[0-9a-f]{64}$/u.test(file.hashes[0].content)));
});
