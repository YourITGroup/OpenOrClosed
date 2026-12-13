/// <reference types="vitest/config" />
import { defineConfig } from "vite";
import { configDefaults } from "vitest/config";

export default defineConfig({
  test: {
    projects: [
      {
        // Pure logic and API classes. Stays on node: it is fast, and manifest modules imported
        // here must not need a DOM (see src/localization/en.test.ts).
        extends: true,
        test: {
          name: "unit",
          environment: "node",
          include: ["src/**/*.test.ts"],
          exclude: [...configDefaults.exclude, "src/**/*.element.test.ts"],
        },
      },
      {
        // Lit elements, rendered into happy-dom. The backoffice packages ship directory imports
        // that node's ESM loader refuses, so they are inlined (transformed by vite) here.
        extends: true,
        test: {
          name: "component",
          environment: "happy-dom",
          include: ["src/**/*.element.test.ts"],
          setupFiles: ["src/test/component-setup.ts"],
          server: { deps: { inline: [/@umbraco/] } },
        },
      },
    ],
  },
  build: {
    lib: {
      entry: "src/bundle.manifests.ts", // Bundle registers one or more manifests
      formats: ["es"],
      fileName: "open-or-closed",
    },
    outDir: "../wwwroot/App_Plugins/OpenOrClosed", // your web component will be saved in this location
    emptyOutDir: true,
    sourcemap: true,
    rollupOptions: {
      external: [/^@umbraco/],
    },
  },
    base: "/App_Plugins/OpenOrClosed/", // the base path of the app in the browser (used for assets)
});