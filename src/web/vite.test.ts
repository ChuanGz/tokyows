import { createServer } from "vite";
import { expect, it } from "vitest";

it("serves api.ts locally without sending the module through the API proxy", async () => {
  const server = await createServer({
    configFile: "./vite.config.ts",
    server: {
      host: "127.0.0.1",
      port: 0,
      strictPort: true,
      hmr: false,
    },
  });

  try {
    await server.listen();
    const address = server.httpServer?.address();
    if (!address || typeof address === "string") {
      throw new Error("The test server has no TCP address.");
    }

    const response = await fetch("http://127.0.0.1:" + address.port.toString() + "/api.ts");

    expect(response.status).toBe(200);
    expect(await response.text()).toContain("export async function loadSamples");
  } finally {
    await server.close();
  }
});
