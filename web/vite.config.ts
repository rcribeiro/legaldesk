import path from "node:path";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// In compose the API is at http://api:5080; outside it, at localhost.
const apiTarget = process.env.API_PROXY_TARGET ?? "http://localhost:5080";
const proxy = { "/api": apiTarget, "/health": apiTarget };

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: { alias: { "@": path.resolve(import.meta.dirname, "src") } },
  server: {
    host: "0.0.0.0",
    port: 5173,
    strictPort: true,
    watch: { usePolling: true },
    proxy,
  },
  // `vite preview` serves the production build (web/dist) on the same port and proxy: CI's e2e runs against it
  // (compose.yaml, WEB_SCRIPT=preview), so the browser gets the bundles users get and no dev server runs.
  preview: { host: "0.0.0.0", port: 5173, strictPort: true, proxy },
});
