import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    environment: "jsdom",
    coverage: {
      include: ["**/*.tsx", "**/*.ts"],
      exclude: ["**/*.test.ts", "**/*.test.tsx", "*.config.ts", "main.tsx", "node_modules/**"],
    },
  },
});
