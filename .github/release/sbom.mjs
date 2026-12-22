// The bill of materials of a release (audit OPS-01; CycloneDX 1.6): what the archive holds — the NuGet packages the
// published server runs with (ODC.Web.deps.json, written by the build, not the lock files, which also name analyzers and
// test tools), the npm packages of the built client (pnpm sbom --prod) and the modules of the IIT library
// (Native/iit/manifest.json). It needs no package of its own, so the release runs no further third-party code.
//   node .github/release/sbom.mjs --version 1.0.0 --commit SHA --deps ODC.Web.deps.json --npm npm.json --iit manifest.json --out FILE
// Self-test: node --test .github/release/sbom.test.mjs.
import { createHash } from "node:crypto";
import { readFileSync, writeFileSync } from "node:fs";
import { parseArgs } from "node:util";
import { pathToFileURL } from "node:url";

/**
 * The NuGet packages of a published application.
 * @param {{ libraries: Record<string, { type: string, sha512?: string }> }} deps The parsed .deps.json.
 * @returns {object[]} The components.
 */
export function nugetComponents(deps) {
    return Object.entries(deps.libraries)
        .filter(([, library]) => library.type === "package")
        .map(([key, library]) => {
            const [name, version] = key.split("/");
            const purl = `pkg:nuget/${encodeURIComponent(name)}@${encodeURIComponent(version)}`;
            return {
                type: "library",
                name,
                version,
                purl,
                "bom-ref": purl,
                // NuGet's own hash of the package's content (packages.lock.json: contentHash). It is not the SHA-512 of the
                // .nupkg file, whose signature it leaves out, so it is no "hash" of CycloneDX.
                ...(library.sha512 ? { properties: [{ name: "nuget:contentHash", value: library.sha512 }] } : {}),
            };
        });
}

/**
 * The files of the IIT library the archive ships: the modules of the server's platform and those of the browser.
 * @param {Record<string, unknown>} manifest The parsed Native/iit/manifest.json.
 * @param {string[]} groups The groups of the manifest that ship.
 * @returns {object[]} The components.
 */
export function iitComponents(manifest, groups) {
    return groups.flatMap((group) => {
        const files = manifest[group];
        if (typeof files !== "object" || files === null || Object.keys(files).length === 0) {
            throw new Error(`The IIT manifest holds no group "${group}".`);
        }

        return Object.entries(files).map(([name, hash]) => ({
            type: "file",
            name,
            "bom-ref": `iit:${group}/${name}`,
            supplier: { name: "АТ «ІІТ» (iit.com.ua)" },
            hashes: [{ alg: "SHA-256", content: String(hash).toLowerCase() }],
            properties: [{ name: "odc:iitGroup", value: group }],
        }));
    });
}

/**
 * The serial number of a bill, which the attestation asks for: the same release always gets the same one.
 * @param {string} version The version.
 * @param {string} commit The commit.
 * @returns {string} A UUID (version 8: made of a hash) as a URN.
 */
export function serialNumberOf(version, commit) {
    const hex = createHash("sha256").update(`odc ${version} ${commit}`).digest("hex");
    return `urn:uuid:${hex.slice(0, 8)}-${hex.slice(8, 12)}-8${hex.slice(13, 16)}-a${hex.slice(17, 20)}-${hex.slice(20, 32)}`;
}

/**
 * Puts the bill together.
 * @param {{ version: string, commit: string, deps: object, npm: { components: object[], dependencies?: object[] }, iit: object, groups: string[] }} parts What the archive holds.
 * @returns {object} The CycloneDX document.
 */
export function billOf({ version, commit, deps, npm, iit, groups }) {
    const nuget = nugetComponents(deps);
    if (nuget.length === 0 || !Array.isArray(npm.components) || npm.components.length === 0) {
        throw new Error("The bill would name no NuGet or no npm package: an input is wrong.");
    }

    const root = `pkg:generic/odc@${version}`;
    const components = [...nuget, ...npm.components, ...iitComponents(iit, groups)];
    const known = new Set(components.map((component) => component["bom-ref"]));
    if (known.size !== components.length) {
        throw new Error("Two components of the bill share a reference.");
    }

    return {
        $schema: "http://cyclonedx.org/schema/bom-1.6.schema.json",
        bomFormat: "CycloneDX",
        specVersion: "1.6",
        serialNumber: serialNumberOf(version, commit),
        version: 1,
        metadata: {
            component: { type: "application", name: "odc", version, "bom-ref": root, properties: [{ name: "odc:commit", value: commit }] },
        },
        components,
        dependencies: (npm.dependencies ?? []).filter((dependency) => known.has(dependency.ref)),
    };
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    const text = { type: "string" };
    const { values } = parseArgs({ options: { version: text, commit: text, deps: text, npm: text, iit: text, out: text } });
    /**
     * Reads a JSON file.
     * @param {string} path The path.
     * @returns {object} Its content.
     */
    const read = (path) => JSON.parse(readFileSync(path, "utf8"));
    const bill = billOf({
        version: values.version,
        commit: values.commit,
        deps: read(values.deps),
        npm: read(values.npm),
        iit: read(values.iit),
        groups: ["linux-x64", "browser"],
    });
    writeFileSync(values.out, `${JSON.stringify(bill, null, 2)}\n`);
    console.log(`${values.out}: ${bill.components.length} components`);
}
