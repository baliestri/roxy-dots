import { defineCollection } from "astro:content";
import { glob } from "astro/loaders";
import { z } from "astro/zod";
import { pageSlug } from "./lib/routes.ts";

/** Every page of every version, identified by the version and the slug, such as `v1.3.0/queries`. */
const wiki = defineCollection({
  loader: glob({
    base: "./.versions",
    pattern: "*/wiki/**/*.md",
    generateId: ({ entry }) => {
      const [version = "", , ...path] = entry.split("/");
      return `${version}/${pageSlug(path.join("/"))}`;
    }
  }),
  schema: z.object({})
});

export const collections = { wiki };
