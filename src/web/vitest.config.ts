import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    environment: "jsdom",
    exclude: ["e2e/**", "node_modules/**"],
    coverage: {
      include: ["**/*.tsx", "**/*.ts"],
      exclude: ["**/*.test.ts", "**/*.test.tsx", "*.config.ts", "e2e/**", "main.tsx", "node_modules/**"],
    },
  },
});
