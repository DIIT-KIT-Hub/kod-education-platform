/**
 * The service worker of the cabinet's notifications, registered only when a person turns them on in this browser
 * (`src/shared/push/browserPush.ts`). It shows what the server sent and opens the cabinet at it; it keeps nothing, caches
 * nothing and takes no part in the requests of the pages. Its Content-Security-Policy allows it no connection at all.
 */

/**
 * What the server sends (`PushPayload`), encrypted for this browser alone.
 * @typedef {object} PushMessage
 * @property {string} title What happened.
 * @property {string} [body] The number or title of the item.
 * @property {string} [url] The path of the item in the cabinet.
 * @property {string} [tag] A newer message with the same tag replaces the older one on the screen.
 * @property {string} [lang] The language of the texts.
 */

/**
 * Reads a message. One that cannot be read is shown by the cabinet's name: a browser takes the permission away from a
 * worker that receives messages and shows nothing.
 * @param {PushMessageData | null} data What came.
 * @returns {PushMessage} The message.
 */
function read(data) {
    try {
        const message = data?.json();
        if (typeof message?.title === "string" && message.title !== "") {
            return message;
        }
    } catch {
        // Shown by the name alone.
    }

    return { title: "КОД", lang: "uk" };
}

/**
 * The address a notification leads to: a page of the cabinet, never another site.
 * @param {unknown} path The path from the message.
 * @returns {string} The address.
 */
function addressOf(path) {
    const home = `${self.location.origin}/`;
    if (typeof path !== "string") {
        return home;
    }

    try {
        const url = new URL(path, home);
        return url.origin === self.location.origin ? url.href : home;
    } catch {
        return home;
    }
}

/**
 * Shows the tab that is already at an address, or opens a new one. Another tab of the cabinet is left alone: it may hold
 * something unfinished.
 * @param {string} address The address.
 * @returns {Promise<void>} Resolves once a tab is in front.
 */
async function open(address) {
    const windows = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
    const there = windows.find((client) => client.url === address);
    await (there ? there.focus() : self.clients.openWindow(address));
}

self.addEventListener("install", () => {
    // A new version has nothing to wait for: no page depends on it.
    self.skipWaiting();
});

self.addEventListener("push", (event) => {
    const { title, body, url, tag, lang } = read(event.data);
    event.waitUntil(
        self.registration.showNotification(title, {
            body: typeof body === "string" ? body : "",
            icon: "/favicon.svg",
            lang: typeof lang === "string" ? lang : "uk",
            data: { address: addressOf(url) },
            ...(typeof tag === "string" ? { tag } : {}),
        }),
    );
});

self.addEventListener("notificationclick", (event) => {
    event.notification.close();
    event.waitUntil(open(addressOf(event.notification.data?.address)));
});
