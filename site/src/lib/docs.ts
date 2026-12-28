import type { MarkdownHeading } from "astro";
import { getCollection, render } from "astro:content";
import extracted from "../../.versions/versions.json";
import { buildNavigation, checkNavigation, type NavigationGroup, pageInVersion, pageTitle } from "./navigation.ts";
import { docPath } from "./routes.ts";
import { newestRelease, type Version } from "./versions.ts";

export interface DocPage {
  slug: string;
  title: string;
  html: string;
  headings: MarkdownHeading[];
  /** The file, from the root of the repository. */
  file: string;
}

export interface DocVersion extends Version {
  pages: ReadonlyMap<string, DocPage>;
  navigation: NavigationGroup[];
}

/** From the newest to the oldest. */
export const versions: readonly Version[] = extracted;

export const newest = newestRelease(versions);

/** The address of a page, which has no version when it is of the newest release. */
export function pagePath(slug: string, version: string): string {
  return docPath(slug, version === newest.name ? undefined : version);
}

/** The page of `target` that corresponds to a slug. */
export function matchingPath(slug: string, target: DocVersion): string {
  return pagePath(pageInVersion(slug, new Set(target.pages.keys())), target.name);
}

async function load(): Promise<DocVersion[]> {
  const pages = await Promise.all(
    (await getCollection("wiki")).map(async (entry) => {
      const [version = "", ...slug] = entry.id.split("/");
      if (!entry.rendered || !entry.filePath) {
        throw new Error(`${entry.id} was not rendered.`);
      }

      const page: DocPage = {
        slug: slug.join("/"),
        title: pageTitle(entry.body ?? "", entry.id),
        html: entry.rendered.html,
        headings: (await render(entry)).headings,
        file: entry.filePath.slice(entry.filePath.indexOf("/wiki/") + 1)
      };
      return { version, page };
    })
  );
  const loaded = versions.map((version): DocVersion => {
    const own = pages.filter((candidate) => candidate.version === version.name).map((candidate) => candidate.page);
    return { ...version, pages: new Map(own.map((page) => [page.slug, page])), navigation: buildNavigation(own) };
  });

  const problems = checkNavigation(new Map(loaded.map((version) => [version.name, [...version.pages.keys()]])));
  if (problems.length > 0) {
    throw new Error(problems.join("\n"));
  }

  return loaded;
}

let documentation: Promise<DocVersion[]> | undefined;

/** Loads every version once per build. */
export function loadDocs(): Promise<DocVersion[]> {
  documentation ??= load();
  return documentation;
}
