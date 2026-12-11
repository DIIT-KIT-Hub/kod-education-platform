import { defineConfig, devices } from "@playwright/test";

/**
 * The end-to-end tests (`pnpm e2e`): the built client on a running ODC.Web with the demo data, isolated from real people
 * (`pnpm e2e:server` starts one on its own database). `E2E_BASE_URL` is its address (https://localhost:7181 by default),
 * `E2E_CHANNEL` an installed browser to use instead of the downloaded Chromium (`msedge`, `chrome`), `E2E_PASSWORD` the
 * server's demo password and `E2E_MAIL_DIR` its e-mail pickup folder (both default to what `pnpm e2e:server` uses), `E2E_TRACE=1` records a
 * trace of every failed test.
 * Tests share one server and its data, so they run one at a time.
 */
export default defineConfig({
    testDir: "e2e",
    globalSetup: "./e2e/support/global-setup.ts",
    timeout: 120_000,
    expect: { timeout: 15_000 },
    fullyParallel: false,
    workers: 1,
    retries: 0,
    // On CI the github reporter also annotates every failure (readable without signing in, unlike the job's log).
    reporter: process.env.CI ? [["list"], ["github"], ["html", { open: "never", outputFolder: "playwright-report" }]] : "list",
    use: {
        baseURL: process.env.E2E_BASE_URL ?? "https://localhost:7181",
        ignoreHTTPSErrors: true,
        locale: "uk-UA",
        timezoneId: "Europe/Kyiv",
        // A trace makes every full load several times slower (the walk of every route: 18 s → 4.5 min): only on request.
        trace: process.env.E2E_TRACE ? "retain-on-failure" : "off",
        screenshot: "only-on-failure",
        ...devices["Desktop Chrome"],
        ...(process.env.E2E_CHANNEL ? { channel: process.env.E2E_CHANNEL } : {}),
    },
});
