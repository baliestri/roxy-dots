import { satteri } from "@astrojs/markdown-satteri";
import tailwindcss from "@tailwindcss/vite";
import { defineConfig, passthroughImageService } from "astro/config";
import { wikiPlugin } from "./src/plugins/wiki.ts";

export default defineConfig({
  site: "https://roxy.baliestri.dev",
  trailingSlash: "never",
  // One file per page, so that GitHub Pages does not redirect `/changelog` to `/changelog/`.
  build: { format: "file" },
  image: { service: passthroughImageService() },
  markdown: {
    processor: satteri({ mdastPlugins: [wikiPlugin] }),
    shikiConfig: {
      themes: { light: "github-light-default", dark: "github-dark-default" },
      defaultColor: "light-dark()"
    }
  },
  vite: { plugins: [tailwindcss()] }
});
