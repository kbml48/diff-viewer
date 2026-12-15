import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

export default defineConfig({
  plugins: [react()],
  // Development (CONTRIBUTING.md, "Web view"): the API comes from a running diffview. changeOrigin
  // sends Host: 127.0.0.1:4280, the only Host header (with localhost) that the server accepts.
  server: {
    proxy: {
      "/api": { target: "http://127.0.0.1:4280", changeOrigin: true },
    },
  },
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test-setup.ts"],
    coverage: {
      provider: "v8",
      include: ["src/**/*.{ts,tsx}"],
      exclude: ["src/main.tsx", "src/test-setup.ts", "src/**/*.test.{ts,tsx}"],
      reporter: ["text", "lcov"],
    },
  },
});
