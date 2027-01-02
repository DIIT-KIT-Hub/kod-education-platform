// Makes the work lists of a corpus run from what the cabinet's own extraction said of every file
// (<out>/extraction.jsonl, written by TextCorpusTests):
//   <out>/scans.tsv   what the cabinet takes for a scan: the recognizer reads it, as the worker would
//   <out>/texts.tsv   every PDF: Poppler reads its text too, as a reference for our own reader, also where ours refused the file
//   <out>/check.tsv   one in <every> of those, recognized as well: a picture of a page whose text is known
//   <out>/scans-full.tsv  one in <deep> of the scans, read within the service's own limits, as for the search (the rest
//                     are read by their first pages only: a day would not be enough for all of them)
// Each line is "<name>\t<path relative to the corpus>".
//   node corpus-lists.cjs <out> [<every> = 6] [<deep> = 10]
const fs = require("node:fs");
const path = require("node:path");

const [out, every = "6", deep = "10"] = process.argv.slice(2);
const rows = fs
    .readFileSync(path.join(out, "extraction.jsonl"), "utf8")
    .split("\n")
    .filter(Boolean)
    .map(line => JSON.parse(line));

/**
 * Writes a work list.
 * @param {string} name The file's name.
 * @param {{ name: string, path: string }[]} items The files.
 */
function write(name, items) {
    fs.writeFileSync(path.join(out, name), items.map(item => `${item.name}\t${item.path}\n`).join(""));
    console.log(`${name}: ${items.length}`);
}

const isPdf = row => row.path.toLowerCase().endsWith(".pdf");
const scans = rows.filter(row => row.isScan);
const texts = rows.filter(row => row.state === "Indexed" && isPdf(row) && !row.isScan);

// The name is a hash of the path, so "one in N" by its first digits is the same choice on every run.
const check = texts.filter(row => parseInt(row.name.slice(0, 6), 16) % Number(every) === 0);
write("scans.tsv", scans);
write("texts.tsv", rows.filter(isPdf));
write("check.tsv", check);

// Those a run already read whole stay on the list.
const done = new Set(fs.existsSync(path.join(out, "ocr-full")) ? fs.readdirSync(path.join(out, "ocr-full")).map(name => name.split(".")[0]) : []);
write("scans-full.tsv", scans.filter(row => done.has(row.name) || parseInt(row.name.slice(6, 12), 16) % Number(deep) === 0));
