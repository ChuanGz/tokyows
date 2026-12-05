import { defineConfig } from "vite";

const proxy = { "/api/": "http://127.0.0.1:5080" };

export default defineConfig({
  build: {
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            { name: "office-geometry", test: /three[\/]build[\/]three\.core\.js$/ },
            { name: "office-renderer", test: /three[\/]build[\/]three\.module\.js$/ },
          ],
        },
      },
    },
  },
  server: { host: "127.0.0.1", port: 5173, strictPort: true, proxy },
  preview: { host: "127.0.0.1", port: 5173, strictPort: true, proxy },
});
