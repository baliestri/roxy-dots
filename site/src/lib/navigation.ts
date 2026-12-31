import { NEXT } from "./versions.ts";

export interface PageRef {
  slug: string;
  title: string;
}

export interface NavigationItem extends PageRef {
  description: string;
  children: PageRef[];
}

export interface NavigationGroup {
  label: string;
  items: NavigationItem[];
}

/** Rules are listed under the page of the diagnostics, and are not declared one by one. */
const RULES = "diagnostics/";

/** The order of the pages, shared by every version. Titles come from the pages. */
const DECLARED: readonly { label: string; pages: Readonly<Record<string, string>> }[] = [
  {
    label: "Start",
    pages: {
      "getting-started": "Requirements, referencing the runtime, and a first program."
    }
  },
  {
    label: "Core",
    pages: {
      "components-and-storage": "Components, tags, entities, Worlds, access scopes, and ownership.",
      buffers: "A list of elements per entity, inside the chunk or outside it.",
      "cleanup-components": "Releasing what is outside the World when an entity is destroyed.",
      cloning: "Copies of an entity and of the ones that belong to it.",
      queries: "Prepared queries, permissions, and chunk traversal.",
      "command-buffers": "Recording structural changes and playing them back.",
      resources: "One value per type owned by a World, outside its entities."
    }
  },
  {
    label: "Systems",
    pages: {
      "systems-and-modules": "Generated system runners and generated registration.",
      schedules: "Running systems in ordered groups, with declared order and concurrent groups.",
      "parallel-systems": "Systems whose chunks run on several threads, and what they must not share.",
      jobs: "Work scheduled on the worker pool, with handles and dependencies."
    }
  },
  {
    label: "Space",
    pages: {
      hierarchies: "Entities that have a parent, move with it, and are destroyed with it."
    }
  },
  {
    label: "Data",
    pages: {
      "native-collections": "Arrays, lists, hash maps, and queues in native memory, and their allocators.",
      snapshots: "Saving a World to bytes and restoring it."
    }
  },
  {
    label: "Engines",
    pages: {
      godot: "Drawing crowds of entities in Godot C# projects.",
      stride: "Drawing crowds of entities in Stride projects.",
      monogame: "Using the runtime in MonoGame and FNA games."
    }
  },
  {
    label: "Reference",
    pages: {
      diagnostics: "The ROXY errors, warnings, and automatic fixes.",
      "memory-and-observability": "Chunk layout, allocation guarantees, and statistics.",
      benchmarks: "What is measured and how to run it."
    }
  }
];

const DECLARED_SLUGS = DECLARED.flatMap((group) => Object.keys(group.pages));

/** Reads the title of a page, which is always its first line. */
export function pageTitle(body: string, page: string): string {
  const title = /^#\s+(.+)/.exec(body)?.[1];
  if (!title) {
    throw new Error(`${page} does not start with a title.`);
  }

  return title.replaceAll("`", "").trim();
}

/** Returns the navigation of a version, with only the pages it has. */
export function buildNavigation(pages: readonly PageRef[]): NavigationGroup[] {
  const titles = new Map(pages.map((page) => [page.slug, page.title]));
  const rules = pages.filter((page) => page.slug.startsWith(RULES)).toSorted((a, b) => (a.slug < b.slug ? -1 : 1));
  return DECLARED.map((group) => ({
    label: group.label,
    items: Object.entries(group.pages).flatMap(([slug, description]) => {
      const title = titles.get(slug);
      return title ? [{ slug, title, description, children: slug === "diagnostics" ? rules : [] }] : [];
    })
  })).filter((group) => group.items.length > 0);
}

/**
 * Compares the pages of every version, given as slugs, with the declared ones. A declared page that no version has is
 * only a mistake when the working tree is one of them: in the releases alone, it may be waiting for the next one.
 */
export function checkNavigation(versions: ReadonlyMap<string, readonly string[]>): string[] {
  const declared = new Set(DECLARED_SLUGS);
  const found = new Set([...versions.values()].flat());
  const unused = versions.has(NEXT) ? DECLARED_SLUGS.filter((slug) => !found.has(slug)) : [];
  return [
    ...[...versions].flatMap(([version, slugs]) =>
      slugs
        .filter((slug) => slug !== "" && !slug.startsWith(RULES) && !declared.has(slug))
        .map((slug) => `${version}/${slug} is not in the navigation.`)
    ),
    ...unused.map((slug) => `${slug} is in the navigation, but no version has it.`)
  ];
}

export interface Neighbors {
  previous: PageRef | undefined;
  next: PageRef | undefined;
}

export function neighbors(groups: readonly NavigationGroup[], slug: string): Neighbors {
  const items = groups.flatMap((group) => group.items);
  const index = items.findIndex((item) => item.slug === slug);
  return index < 0 ? { previous: undefined, next: undefined } : { previous: items[index - 1], next: items[index + 1] };
}

/** The page to open when the reader changes the version: the same one, or the index when it does not exist there. */
export function pageInVersion(slug: string, slugs: ReadonlySet<string>): string {
  return slugs.has(slug) ? slug : "";
}
