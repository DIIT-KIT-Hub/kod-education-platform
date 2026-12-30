/**
 * The key in session storage of the moment the page last reloaded for a newer build.
 */
const reloadedKey = "odc:reloaded-for-build";

/** How soon after a reload another one is not made, in milliseconds: a chunk that is really missing would reload forever. */
const pause = 60_000;

/**
 * Asks whether the server gives the page again. Without a connection, or while only the proxy answers, a reload would
 * close the whole cabinet with everything typed in it.
 * @returns Whether it does.
 */
async function servesPage(): Promise<boolean> {
    try {
        return (await fetch("/", { cache: "no-store" })).ok;
    } catch {
        return false;
    }
}

/**
 * Reloads the page once a newer build took its files away. A new build renames them: a page opened before it fails to load
 * a page chunk it has not loaded yet, which Vite reports as `vite:preloadError`. The same report comes when there is no
 * connection, and then a reload lost the drafts of the whole cabinet (review R11-E05): so the failure is left to the route,
 * whose error page stands in the shell, and the page reloads only when the server answers.
 * @param reload Loads the page anew.
 * @returns Stops the watching.
 */
export function watchNewBuild(reload: () => void): () => void {
    let asking = false;
    const onFailure = () => {
        if (asking || Date.now() - Number(sessionStorage.getItem(reloadedKey) ?? 0) < pause) {
            return;
        }

        asking = true;
        void servesPage().then((served) => {
            asking = false;
            if (served) {
                sessionStorage.setItem(reloadedKey, String(Date.now()));
                reload();
            }
        });
    };
    window.addEventListener("vite:preloadError", onFailure);
    return () => window.removeEventListener("vite:preloadError", onFailure);
}
