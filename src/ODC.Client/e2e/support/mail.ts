import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { mailFolder } from "./environment";

/**
 * Decodes the parts of a MIME message well enough to read its text (base64 and quoted-printable bodies; 8-bit parts
 * are readable as they are).
 * @param raw The message as stored by the pickup folder.
 * @returns The raw message followed by every decoded part.
 */
function decodedText(raw: string): string {
    const parts = [raw];
    for (const { encoding, body } of encodedBodies(raw)) {
        if (encoding === "base64") {
            parts.push(Buffer.from(body.replace(/\s+/g, ""), "base64").toString("utf8"));
        } else {
            const bytes = body
                .replace(/=\r?\n/g, "")
                .replace(/=([0-9A-F]{2})/gi, (_, hex: string) => String.fromCharCode(parseInt(hex, 16)));
            parts.push(Buffer.from(bytes, "latin1").toString("utf8"));
        }
    }

    return parts.join("\n");
}

/**
 * Finds the base64 and quoted-printable bodies of a MIME message line by line (no backtracking pattern): after a
 * `Content-Transfer-Encoding` header, the rest of the part's headers up to the empty line, then the body up to the next
 * boundary line (`--…`) or the end.
 * @param raw The message.
 * @returns The bodies with their encodings.
 */
function encodedBodies(raw: string): { encoding: "base64" | "quoted-printable"; body: string }[] {
    const lines = raw.split(/\r?\n/);
    const found: { encoding: "base64" | "quoted-printable"; body: string }[] = [];
    for (let i = 0; i < lines.length; i++) {
        const header = /^Content-Transfer-Encoding:\s*(base64|quoted-printable)\b/i.exec(lines[i] ?? "");
        if (!header?.[1]) {
            continue;
        }

        const encoding = header[1].toLowerCase() === "base64" ? "base64" : "quoted-printable";
        let start = i + 1;
        while (start < lines.length && (lines[start] ?? "").trim() !== "") {
            start++;
        }

        let end = start + 1;
        while (end < lines.length && !(lines[end] ?? "").startsWith("--")) {
            end++;
        }

        const body = lines.slice(start + 1, end).join("\n");
        if (body.trim() !== "") {
            found.push({ encoding, body });
        }

        i = end - 1;
    }

    return found;
}

/**
 * Waits for the newest e-mail to an address written after a moment and returns the one-time code it carries (the
 * plain text part has the code on a line of its own).
 * @param email The recipient.
 * @param since The moment the code was asked for (ms).
 * @param timeout How long to wait (ms).
 * @param pattern How the code looks, its first group: six digits on a line of their own unless told otherwise.
 * @returns The code.
 */
export async function codeFromMail(email: string, since: number, timeout = 30_000, pattern = /^\s*(\d{6})\s*$/m): Promise<string> {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
        if (existsSync(mailFolder)) {
            const messages = readdirSync(mailFolder)
                .filter((name) => name.endsWith(".eml"))
                .map((name) => join(mailFolder, name))
                .filter((path) => statSync(path).mtimeMs >= since - 2000)
                .sort((a, b) => statSync(b).mtimeMs - statSync(a).mtimeMs);
            for (const path of messages) {
                const raw = readWhole(path);
                if (raw === null) {
                    continue;
                }

                // Long headers are folded onto the next lines (the address follows the encoded name).
                const text = decodedText(raw).replace(/\r?\n[ \t]+/g, " ");
                const to = /^To:.*$/im.exec(text)?.[0] ?? "";
                const code = pattern.exec(text)?.[1];
                if (to.toLowerCase().includes(email.toLowerCase()) && code) {
                    return code;
                }
            }
        }

        await new Promise((resolve) => setTimeout(resolve, 500));
    }

    throw new Error(`No e-mail with a code to ${email} in ${mailFolder}.`);
}

/**
 * Reads a message file, or gives null while the server still writes it (Windows locks the file: EBUSY) so the caller
 * looks again on its next round.
 * @param path The file.
 * @returns The text, or null when the file cannot be read yet.
 */
function readWhole(path: string): string | null {
    try {
        return readFileSync(path, "utf8");
    } catch (error) {
        if (error instanceof Error && "code" in error && (error.code === "EBUSY" || error.code === "EPERM" || error.code === "ENOENT")) {
            return null;
        }

        throw error;
    }
}
