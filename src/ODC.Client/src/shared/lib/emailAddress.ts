/** The most characters of an address (the ASCII form of its domain counts). */
const MAX_LENGTH = 256;

/** The part before "@" the cabinet keeps: Latin letters, digits and the usual signs, dots only between them. */
const MAILBOX = /^[a-z0-9!#$%&'*+/=?^_`{|}~-]+(?:\.[a-z0-9!#$%&'*+/=?^_`{|}~-]+)*$/i;

/** A label of a host name in its ASCII form. */
const LABEL = /^[a-z0-9](?:[a-z0-9-]*[a-z0-9])?$/;

/**
 * A last label added to the domain while the URL parser reads it. Without it the parser takes a domain that ends in a
 * number for an IPv4 address: it refuses `example.123` and turns `1234` into `0.0.4.210`, whose dots let it pass for a full
 * domain, while the server reads both as they are typed (review R6-A05).
 */
const LAST_LABEL = ".a";

/** An address taken apart. */
interface AddressParts {
    /** The part before the last "@". */
    mailbox: string;
    /** The domain in its ASCII form (`xn--…` for another script). */
    domain: string;
}

/**
 * Takes an address apart as the server does (`EmailAddress`): the domain of any script in its ASCII form. Whether a
 * typed `xn--…` label decodes is left to the server: the URL parsers of browsers differ (a newer one lets `xn--zz.com`
 * pass).
 * @param value The typed address.
 * @returns The parts, or null when there is no mailbox or the domain is no host name.
 */
function partsOf(value: string): AddressParts | null {
    const address = value.trim();
    const at = address.lastIndexOf("@");
    const typed = address.slice(at + 1);

    // Characters a host name never has, which the URL parser would read as the end of it or decode.
    if (at <= 0 || typed === "" || /[\s/\\:?#%[\]@]/u.test(typed)) {
        return null;
    }

    let domain: string;
    try {
        domain = new URL(`http://${typed}${LAST_LABEL}`).hostname.slice(0, -LAST_LABEL.length);
    } catch {
        return null;
    }

    const valid = domain.split(".").every((label) => LABEL.test(label)) && at + 1 + domain.length <= MAX_LENGTH;
    return valid ? { mailbox: address.slice(0, at), domain } : null;
}

/**
 * Tells whether the cabinet can find an account by an address (the sign-in): a domain of any script; the mailbox is not
 * judged, since an account made before the rule may have one outside Latin.
 * @param value The typed address.
 * @returns Whether to ask the server.
 */
export function canSignInWith(value: string): boolean {
    const parts = partsOf(value);
    return parts !== null && !/[\s@]/u.test(parts.mailbox);
}

/**
 * Tells whether the server keeps an address (`EmailAddress.Normalize`): a Latin mailbox and a domain of any script,
 * `ivan@пошта.укр` too.
 * @param value The typed address.
 * @returns Whether it is one.
 */
export function isEmailAddress(value: string): boolean {
    const parts = partsOf(value);
    return parts !== null && MAILBOX.test(parts.mailbox);
}

/**
 * Tells whether an address may be entered for a person: the server's rule, and a dot in the domain, so a forgotten
 * ending (`ivan@gmail`) is noticed at once.
 * @param value The typed address.
 * @returns Whether it may.
 */
export function isFullEmailAddress(value: string): boolean {
    return isEmailAddress(value) && partsOf(value)?.domain.includes(".") === true;
}
