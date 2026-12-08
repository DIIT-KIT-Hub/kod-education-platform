import { expect, it } from "vitest";
import { api } from "@/shared/api/client";
import { mockApi } from "./server";

it("probe: what a failed fetch throws", async () => {
    mockApi("get", "/api/v1/news/{slug}", () => Response.error());
    let described = "";
    try {
        await api.GET("/api/v1/news/{slug}", { params: { path: { slug: "x" } } });
    } catch (error) {
        const e = error as { name?: string; message?: string; cause?: unknown; constructor?: { name?: string } };
        described = `${Object.prototype.toString.call(error)} name=${e.name} ctor=${e.constructor?.name} instTypeError=${error instanceof TypeError} message=${e.message} cause=${String(e.cause)}`;
    }

    expect(described).toBe("");
});
