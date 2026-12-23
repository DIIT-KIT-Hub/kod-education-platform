/**
 * The browsers by the mark each leaves in its user agent. The order decides: almost every browser also names Chrome or
 * Safari, so those two come last.
 */
const browsers: readonly (readonly [mark: RegExp, name: string])[] = [
    [/\bEdg(?:e|A|iOS)?\//u, "Edge"],
    [/\b(?:OPR|OPT|Opera)\//u, "Opera"],
    [/\bSamsungBrowser\//u, "Samsung Internet"],
    [/\b(?:Firefox|FxiOS)\//u, "Firefox"],
    [/\b(?:Chrome|CriOS)\//u, "Chrome"],
    [/\bVersion\/.*\bSafari\//u, "Safari"],
];

/**
 * The operating systems the same way: Android also names Linux, an iPhone and an iPad also name Mac OS X.
 */
const systems: readonly (readonly [mark: RegExp, name: string])[] = [
    [/\biPhone\b/u, "iOS"],
    [/\biPad\b/u, "iPadOS"],
    [/\bAndroid\b/u, "Android"],
    [/\bWindows\b/u, "Windows"],
    [/\bCrOS\b/u, "ChromeOS"],
    [/\bMacintosh\b/u, "macOS"],
    [/\bLinux\b/u, "Linux"],
];

/**
 * Names the browser and the system of a sign-in by its user agent ("Chrome, Windows"): enough for the owner to recognize
 * the device, never to decide anything, since a browser may call itself whatever it likes.
 * @param userAgent The user agent as the server keeps it.
 * @returns The names, or null when neither is known.
 */
export function describeDevice(userAgent: string | null): string | null {
    const names = [browsers, systems].flatMap((known) => known.find(([mark]) => mark.test(userAgent ?? ""))?.[1] ?? []);
    return names.length > 0 ? names.join(", ") : null;
}
