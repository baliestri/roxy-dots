import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import type { SatteriProcessorOptions } from "@astrojs/markdown-satteri";
import { resolveWikiLink } from "../lib/routes.ts";

type MdastPlugin = NonNullable<SatteriProcessorOptions["mdastPlugins"]>[number];

const EXTRACTED_PAGE = /^(.*\/\.versions\/([^/]+))\/(wiki\/.+)$/;
const filesByVersion = new Map<string, ReadonlySet<string>>();

function filesOf(folder: string): ReadonlySet<string> {
  let files = filesByVersion.get(folder);
  if (!files) {
    files = new Set(JSON.parse(readFileSync(`${folder}/files.json`, "utf8")) as string[]);
    filesByVersion.set(folder, files);
  }

  return files;
}

function convert(url: string, fileURL: URL | undefined): string | undefined {
  const [, folder, version, from] = EXTRACTED_PAGE.exec(fileURL ? fileURLToPath(fileURL) : "") ?? [];
  if (!folder || !version || !from) {
    throw new Error(`${fileURL?.href ?? "A page without a file"} is not a page of an extracted version.`);
  }

  return resolveWikiLink({ url, from, version, files: filesOf(folder) });
}

/**
 * Adapts the pages of `wiki/` without changing their files: removes the title, which the layout shows, and converts
 * the links between files into addresses of the same version.
 */
export const wikiPlugin: MdastPlugin = {
  name: "wiki",
  heading(node, context) {
    if (node.depth === 1 && context.parent(node).type === "root") {
      context.removeNode(node);
    }
  },
  link(node, context) {
    const url = convert(node.url, context.fileURL);
    if (url) context.setField(node, "url", url);
  },
  definition(node, context) {
    const url = convert(node.url, context.fileURL);
    if (url) context.setField(node, "url", url);
  }
};
