// The .NET runtime of the build server must carry the fixes of the security bulletin the packages were updated for
// (review R7-V03): the newest installed Microsoft.NETCore.App and Microsoft.AspNetCore.App of the minimum's major and
// minor version — the ones a framework-dependent app of that version rolls forward to — must be at least the minimum.
// The server checks the same at its start (src/ODC.Web/Hosting/RuntimeVersion.cs); this gate keeps CI from building
// and testing on an older runtime.
//   node .github/dotnet/runtime-gate.mjs 11.0.1
import { execFileSync } from "node:child_process";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

/** The shared frameworks the server runs on. */
export const frameworks = ["Microsoft.NETCore.App", "Microsoft.AspNetCore.App"];

/**
 * Parses a version "major.minor.patch" (a prerelease suffix is ignored).
 * @param {string} text The version.
 * @returns {number[] | null} The three numbers, or null when it is no version.
 */
export function parse(text) {
    const match = /^(\d+)\.(\d+)\.(\d+)(?:[-+].*)?$/u.exec(text.trim());
    return match ? match.slice(1, 4).map(Number) : null;
}

/**
 * Compares two versions.
 * @param {number[]} a The first.
 * @param {number[]} b The second.
 * @returns {number} Negative, zero or positive.
 */
export function compare(a, b) {
    for (let i = 0; i < 3; i++) {
        if (a[i] !== b[i]) {
            return a[i] - b[i];
        }
    }

    return 0;
}

/**
 * The newest installed version of a framework with the major and minor version of the minimum.
 * @param {string} listing The output of dotnet --list-runtimes ("Microsoft.NETCore.App 11.0.1 [path]").
 * @param {string} framework The framework.
 * @param {number[]} minimum The minimum.
 * @returns {number[] | null} The version, or null when none is installed.
 */
export function newest(listing, framework, minimum) {
    let best = null;
    for (const line of listing.split(/\r?\n/u)) {
        const [name, text] = line.trim().split(/\s+/u);
        const version = name === framework && text ? parse(text) : null;
        if (version && version[0] === minimum[0] && version[1] === minimum[1] && (best === null || compare(version, best) > 0)) {
            best = version;
        }
    }

    return best;
}

/**
 * The frameworks whose runtime is missing or older than the minimum.
 * @param {string} listing The output of dotnet --list-runtimes.
 * @param {number[]} minimum The minimum.
 * @returns {string[]} A description of each.
 */
export function shortfalls(listing, minimum) {
    return frameworks.flatMap((framework) => {
        const version = newest(listing, framework, minimum);
        if (version === null) {
            return [`${framework} ${minimum[0]}.${minimum[1]} is not installed`];
        }

        return compare(version, minimum) < 0 ? [`${framework} ${version.join(".")} is older than ${minimum.join(".")}`] : [];
    });
}

/**
 * The command line.
 * @param {string[]} args The minimum version.
 * @returns {number} The exit code.
 */
function main(args) {
    const minimum = parse(args[0] ?? "");
    if (minimum === null) {
        console.error("Usage: node .github/dotnet/runtime-gate.mjs <minimum runtime version, e.g. 11.0.1>");
        return 2;
    }

    const listing = execFileSync("dotnet", ["--list-runtimes"], { encoding: "utf8" });
    console.log(`SDK ${execFileSync("dotnet", ["--version"], { encoding: "utf8" }).trim()}`);
    console.log(listing.trim());
    const missing = shortfalls(listing, minimum);
    for (const text of missing) {
        console.log(`::error title=.NET runtime::${text}: the build server must run the runtime with the security fixes (docs/DEPLOYMENT.md).`);
    }

    return missing.length > 0 ? 1 : 0;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    process.exit(main(process.argv.slice(2)));
}
