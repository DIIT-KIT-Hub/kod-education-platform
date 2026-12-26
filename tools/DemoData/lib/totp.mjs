// The authenticator of a demo account: RFC 6238 codes from the key the cabinet showed at the enrolment.
import { createHmac } from 'node:crypto';

/**
 * Decodes base32.
 * @param {string} text The key as the cabinet shows it.
 * @returns {Buffer} Its bytes.
 */
function base32(text) {
    const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
    let bits = '';
    for (const letter of text.replace(/[\s=]/g, '').toUpperCase()) {
        bits += alphabet.indexOf(letter).toString(2).padStart(5, '0');
    }

    const bytes = [];
    for (let at = 0; at + 8 <= bits.length; at += 8) {
        bytes.push(parseInt(bits.slice(at, at + 8), 2));
    }

    return Buffer.from(bytes);
}

/**
 * The code of a time step.
 * @param {string} key The authenticator's key.
 * @param {number} step The number of the 30-second step.
 * @returns {string} Six digits.
 */
export function totp(key, step) {
    const counter = Buffer.alloc(8);
    counter.writeBigUInt64BE(BigInt(step));
    const mac = createHmac('sha1', base32(key)).update(counter).digest();
    const at = mac[mac.length - 1] & 15;
    return String((mac.readUInt32BE(at) & 0x7fffffff) % 1_000_000).padStart(6, '0');
}

/** The step of this moment. */
export const stepNow = () => Math.floor(Date.now() / 30_000);
