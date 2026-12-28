// Compares every file of the vendored signing library with the SHA-256 the manifest pins, and lists files nobody pins. Reads only.
import { createHash } from "node:crypto";
import { readFileSync, readdirSync, statSync, existsSync } from "node:fs";
import { join } from "node:path";
const root = process.argv[2] ?? ".";
const iit = join(root, "src/ODC.Web/Native/iit");
const manifest = JSON.parse(readFileSync(join(iit, "manifest.json"), "utf8"));
const groups = manifest.groups ?? manifest;
const folders = { browser: join(root, "src/ODC.Web/wwwroot/lib/eusign"), "linux-x64": join(iit, "linux-x64"), "windows-x64": join(iit, "windows-x64") };
for (const [name, folder] of Object.entries(folders)) {
    const pinned = groups[name]?.files ?? groups[name];
    let same = 0; const wrong = [];
    for (const [file, hash] of Object.entries(pinned)) {
        const path = join(folder, file);
        if (existsSync(path) && createHash("sha256").update(readFileSync(path)).digest("hex") === String(hash.sha256 ?? hash)) same++; else wrong.push(file);
    }
    const all = existsSync(folder) ? readdirSync(folder, { recursive: true }).filter((f) => statSync(join(folder, f)).isFile()).map((f) => f.replaceAll("\\", "/")) : [];
    console.log(name, "pinned", Object.keys(pinned).length, "equal", same, "different or missing", wrong, "unpinned", all.filter((f) => !(f in pinned)));
}
