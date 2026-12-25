import { describe, expect, it } from "vitest";
import { mcpConfiguration } from "./mcp";

describe("the settings of an MCP client", () => {
    it("names the address and carries the key in the header alone", () => {
        expect(JSON.parse(mcpConfiguration("https://odc.example.com", "odc_pat_x"))).toEqual({
            mcpServers: {
                odc: { type: "http", url: "https://odc.example.com/api/v1/mcp", headers: { Authorization: "Bearer odc_pat_x" } },
            },
        });
    });
});
