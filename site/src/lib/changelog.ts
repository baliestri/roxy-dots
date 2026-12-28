import { isReleaseTag, type Version } from "./versions.ts";

const REPOSITORY = "https://github.com/baliestri/roxy-dots";

/** The groups of `cliff.toml`, plus the one git-cliff creates for `build` commits. */
export const CATEGORIES = {
  features: "Features",
  fixes: "Bug Fixes",
  refactor: "Refactor",
  docs: "Documentation",
  performance: "Performance",
  styling: "Styling",
  testing: "Testing",
  build: "Build",
  misc: "Miscellaneous Tasks",
  security: "Security",
  revert: "Revert"
} as const;

export type Category = keyof typeof CATEGORIES;

export interface ChangelogEntry {
  scope?: string;
  breaking: boolean;
  /** Markdown, to be read with {@link inlineParts}. */
  message: string;
  hash: string;
  url: string;
}

export interface Contributor {
  name: string;
  pullRequest?: { number: string; url: string };
}

export interface ChangelogRelease {
  tag: string;
  date: string;
  compareUrl?: string;
  releaseUrl: string;
  groups: { category: Category; entries: ChangelogEntry[] }[];
  contributors: Contributor[];
}

const RELEASE = /^## \[(\d+\.\d+\.\d+)\](?:\(([^)]+)\))? - (\d{4}-\d{2}-\d{2})$/;
const GROUP = /^### (.+)$/;
const ENTRY = /^- (?:\*\(([^)]+)\)\* )?(\[\*\*breaking\*\*\] )?(.+) - \(\[([\da-f]+)\]\(([^)]+)\)\)$/;
const CONTRIBUTOR = /^\* @(\S+) made their first contribution(?: in \[#(\d+)\]\(([^)]+)\))?$/;

function readCategory(heading: string): Category | undefined {
  const label = heading.replace(/^[^\p{L}]+/u, "");
  return (Object.keys(CATEGORIES) as Category[]).find((category) => CATEGORIES[category] === label);
}

/** Reads the file git-cliff writes. Any line it does not know is an error, so that nothing is left out in silence. */
export function parseChangelog(source: string): ChangelogRelease[] {
  const releases: ChangelogRelease[] = [];

  const read = (line: string): boolean => {
    const heading = RELEASE.exec(line);
    if (heading) {
      const [, version, compareUrl, date = ""] = heading;
      const tag = `v${version}`;
      releases.push({
        tag,
        date,
        ...(compareUrl ? { compareUrl } : {}),
        releaseUrl: `${REPOSITORY}/releases/tag/${tag}`,
        groups: [],
        contributors: []
      });
      return true;
    }

    const release = releases.at(-1);
    if (!release) return line.startsWith("# ");
    if (line.startsWith("## New Contributors")) return true;

    const category = readCategory(GROUP.exec(line)?.[1] ?? "");
    if (category) {
      release.groups.push({ category, entries: [] });
      return true;
    }

    const contributor = CONTRIBUTOR.exec(line);
    if (contributor) {
      const [, name = "", number, url] = contributor;
      release.contributors.push({ name, ...(number && url ? { pullRequest: { number, url } } : {}) });
      return true;
    }

    const entry = ENTRY.exec(line);
    const group = release.groups.at(-1);
    if (!entry || !group) return false;

    const [, scope, breaking, message = "", hash = "", url = ""] = entry;
    group.entries.push({ ...(scope ? { scope } : {}), breaking: Boolean(breaking), message, hash, url });
    return true;
  };

  for (const [index, text] of source.split("\n").entries()) {
    const line = text.trim();
    if (line && !read(line)) {
      throw new Error(`CHANGELOG.md:${index + 1}: cannot read "${line}".`);
    }
  }

  return releases;
}

export interface InlinePart {
  text: string;
  code?: true;
  url?: string;
}

/** Splits the message of a commit into text, code, and links. */
export function inlineParts(message: string): InlinePart[] {
  return message
    .split(/(`[^`]+`|\[[^\]]+\]\([^)]+\))/)
    .filter(Boolean)
    .map((text) => {
      const link = /^\[([^\]]+)\]\(([^)]+)\)$/.exec(text);
      if (link?.[1] && link[2]) return { text: link[1], url: link[2] };
      return /^`.+`$/.test(text) ? { text: text.slice(1, -1), code: true } : { text };
    });
}

/** Compares the releases of the changelog with the tags. A working tree may have a release that is being prepared. */
export function checkReleases(releases: readonly ChangelogRelease[], versions: readonly Version[]): string[] {
  const tags = versions.map((version) => version.name).filter(isReleaseTag);
  const listed = releases.map((release) => release.tag);
  const isPreparing = versions.some((version) => !version.released);
  return [
    ...listed
      .filter((tag, index) => !tags.includes(tag) && !(isPreparing && index === 0))
      .map((tag) => `The changelog has ${tag}, which has no tag.`),
    ...tags.filter((tag) => !listed.includes(tag)).map((tag) => `The changelog does not have ${tag}.`)
  ];
}
