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
    const encoded = /Content-Transfer-Encoding:\s*(base64|quoted-printable)[^\n]*\n(?:[^\n]*\S[^\n]*\n)*?\r?\n([\s\S]*?)(?=\r?\n--|$)/gi;
    for (const [, encoding, body] of raw.matchAll(encoded)) {
        if (!body) {
            continue;
        }

        if (encoding?.toLowerCase() === "base64") {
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
 * Waits for the newest e-mail to an address written after a moment and returns the one-time code it carries (the
 * plain text part has the code on a line of its own).
 * @param email The recipient.
 * @param since The moment the code was asked for (ms).
 * @param timeout How long to wait (ms).
 * @returns The code.
 */
export async function codeFromMail(email: string, since: number, timeout = 30_000): Promise<string> {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
        if (existsSync(mailFolder)) {
            const messages = readdirSync(mailFolder)
                .filter((name) => name.endsWith(".eml"))
                .map((name) => join(mailFolder, name))
                .filter((path) => statSync(path).mtimeMs >= since - 2000)
                .sort((a, b) => statSync(b).mtimeMs - statSync(a).mtimeMs);
            for (const path of messages) {
                // Long headers are folded onto the next lines (the address follows the encoded name).
                const text = decodedText(readFileSync(path, "utf8")).replace(/\r?\n[ \t]+/g, " ");
                const to = /^To:.*$/im.exec(text)?.[0] ?? "";
                const code = /^\s*(\d{6})\s*$/m.exec(text)?.[1];
                if (to.toLowerCase().includes(email.toLowerCase()) && code) {
                    return code;
                }
            }
        }

        await new Promise((resolve) => setTimeout(resolve, 500));
    }

    throw new Error(`No e-mail with a code to ${email} in ${mailFolder}.`);
}
