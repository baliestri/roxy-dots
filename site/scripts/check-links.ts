import { globSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { parse } from "node-html-parser";
import config from "../astro.config.mjs";

interface Page {
  address: string;
  ids: ReadonlySet<string>;
  links: readonly string[];
  canonical: string | undefined;
}

const LINKS = [
  ["a[href]", "href"],
  ["link[href]", "href"],
  ["script[src]", "src"],
  ["img[src]", "src"],
  ['meta[property="og:image"]', "content"]
] as const;

function readPage(file: string, content: string): Page {
  const root = parse(content);
  return {
    address: `/${file.replace(/(^|\/)index\.html$/, "$1").replace(/\.html$/, "")}`,
    ids: new Set(root.querySelectorAll("[id]").map((element) => element.id)),
    links: LINKS.flatMap(([selector, attribute]) =>
      root.querySelectorAll(selector).map((element) => element.getAttribute(attribute) ?? "")
    ),
    canonical: root.querySelector('link[rel="canonical"]')?.getAttribute("href")
  };
}

/**
 * Reads the built site the way GitHub Pages serves it, and returns every internal address that leads nowhere. A page
 * answers without its extension, and a folder is not a page.
 */
export function checkSite(folder: string, site: string): string[] {
  const pages = new Map<string, Page>();
  for (const file of globSync("**/*.html", { cwd: folder }).toSorted()) {
    const page = readPage(file, readFileSync(join(folder, file), "utf8"));
    pages.set(page.address, page);
  }

  const isFile = (path: string): boolean => statSync(join(folder, path), { throwIfNoEntry: false })?.isFile() ?? false;
  const problems: string[] = [];
  for (const page of pages.values()) {
    const file = `${page.address === "/" ? "index" : page.address.slice(1)}.html`;
    for (const link of new Set(page.links)) {
      const url = new URL(link, new URL(page.address, site));
      if (url.origin !== new URL(site).origin) continue;

      const path = decodeURI(url.pathname);
      const target = pages.get(path);
      const anchor = decodeURIComponent(url.hash.slice(1));
      if (!target && !isFile(path)) {
        problems.push(`${file}: ${path} does not exist`);
      } else if (target && anchor && !target.ids.has(anchor)) {
        problems.push(`${file}: ${path} has no #${anchor}`);
      }
    }
  }

  for (const [, address = ""] of isFile("sitemap.xml")
    ? readFileSync(join(folder, "sitemap.xml"), "utf8").matchAll(/<loc>([^<]*)<\/loc>/g)
    : []) {
    const path = new URL(address).pathname;
    const target = pages.get(path);
    if (!target) {
      problems.push(`sitemap.xml: ${path} does not exist`);
    } else if (target.canonical !== address) {
      problems.push(`sitemap.xml: ${path} is not a canonical address`);
    }
  }

  return problems;
}

if (import.meta.main) {
  const problems = checkSite(fileURLToPath(new URL("../dist/", import.meta.url)), config.site ?? "");
  for (const problem of problems) console.error(problem);
  console.log(problems.length === 0 ? "Every internal link works." : `${problems.length} internal links are broken.`);
  process.exitCode = problems.length === 0 ? 0 : 1;
}
