import { afterEach, describe, expect, it, vi } from "vitest";
import { isApple } from "./platform";

afterEach(() => {
    vi.restoreAllMocks();
});

describe("isApple", () => {
    it.each([
        ["Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 Version/18.0 Safari/605.1.15", true],
        ["Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15", true],
        ["Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/140.0.0.0 Safari/537.36", false],
        ["Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 Chrome/140.0.0.0 Safari/537.36", false],
    ])("reads %s", (agent, apple) => {
        vi.spyOn(navigator, "userAgent", "get").mockReturnValue(agent);

        expect(isApple()).toBe(apple);
    });
});
