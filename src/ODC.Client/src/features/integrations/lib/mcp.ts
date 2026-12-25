/**
 * The settings of an MCP client in the form most of them read: the address of the cabinet and the header with the key. The key
 * itself decides the organization, so the address names none.
 * @param origin The origin of the cabinet.
 * @param token The API key.
 * @returns The JSON.
 */
export function mcpConfiguration(origin: string, token: string): string {
    const server = { type: "http", url: `${origin}/api/v1/mcp`, headers: { Authorization: `Bearer ${token}` } };
    return JSON.stringify({ mcpServers: { odc: server } }, null, 2);
}
