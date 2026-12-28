import { describe, expect, it } from "vitest";
import { checkReleases, inlineParts, parseChangelog } from "../src/lib/changelog.ts";

const REPOSITORY = "https://github.com/baliestri/roxy-dots";
const HASH = "5c39cf6db6d9e4d66b929778a94a7b3034944ab1";
const SAMPLE = `# Roxy DOTS Changelog

## [1.1.0](${REPOSITORY}/compare/v1.0.0..v1.1.0) - 2026-12-22

### ⛰️  Features

- *(entities)* [**breaking**] Remove a - b - ([5c39cf6](${REPOSITORY}/commit/${HASH}))
- Add c ([#12](${REPOSITORY}/issues/12)) - ([5c39cf6](${REPOSITORY}/commit/${HASH}))

### ⚙️ Miscellaneous Tasks

- *(release)* Prepare - ([5c39cf6](${REPOSITORY}/commit/${HASH}))

## [1.0.0] - 2026-12-21

### 🐛 Bug Fixes

- Fix d - ([5c39cf6](${REPOSITORY}/commit/${HASH}))

### Build

- Pack e - ([5c39cf6](${REPOSITORY}/commit/${HASH}))

## New Contributors ❤️

* @github-actions[bot] made their first contribution
* @someone made their first contribution in [#3](${REPOSITORY}/pull/3)
`;

const version = (name: string, released = true): { name: string; date: string; released: boolean } => ({
  name,
  date: "2026-12-22",
  released
});

describe("parseChangelog", () => {
  const releases = parseChangelog(SAMPLE);

  it("reads the releases", () => {
    expect(releases.map((release) => [release.tag, release.date, release.compareUrl])).toEqual([
      ["v1.1.0", "2026-12-22", `${REPOSITORY}/compare/v1.0.0..v1.1.0`],
      ["v1.0.0", "2026-12-21", undefined]
    ]);
    expect(releases[0]?.releaseUrl).toBe(`${REPOSITORY}/releases/tag/v1.1.0`);
  });

  it("reads the entries of each category", () => {
    expect(releases[0]?.groups.map((group) => [group.category, group.entries.length])).toEqual([
      ["features", 2],
      ["misc", 1]
    ]);
    expect(releases[0]?.groups[0]?.entries[0]).toEqual({
      scope: "entities",
      breaking: true,
      message: "Remove a - b",
      hash: "5c39cf6",
      url: `${REPOSITORY}/commit/${HASH}`
    });
    expect(releases[0]?.groups[0]?.entries[1]?.message).toBe(`Add c ([#12](${REPOSITORY}/issues/12))`);
  });

  it("reads the group of build commits, which has no icon", () => {
    expect(releases[1]?.groups.map((group) => group.category)).toEqual(["fixes", "build"]);
  });

  it("reads the contributors", () => {
    expect(releases[1]?.contributors).toEqual([
      { name: "github-actions[bot]" },
      { name: "someone", pullRequest: { number: "3", url: `${REPOSITORY}/pull/3` } }
    ]);
  });

  it.each([
    ["text", "Something else"],
    ["an unknown category", "### 🎉 Party"],
    ["a release without a version", "## [unreleased]"],
    ["an entry without its commit", "- Add e"]
  ])("fails for %s and gives the line", (_, line) => {
    const source = `# Title\n\n## [1.0.0] - 2026-12-21\n\n### 🐛 Bug Fixes\n\n${line}\n`;
    expect(() => parseChangelog(source)).toThrow(`CHANGELOG.md:7: cannot read "${line}"`);
  });

  it("fails for an entry outside a category", () => {
    expect(() => parseChangelog(`## [1.0.0] - 2026-12-21\n- Add - ([5c39cf6](${REPOSITORY}/commit/${HASH}))`)).toThrow(
      "CHANGELOG.md:2"
    );
  });
});

describe("inlineParts", () => {
  it("splits code and links from the text", () => {
    expect(inlineParts("Use `World` in [#12](https://a.b/12) now")).toEqual([
      { text: "Use " },
      { text: "World", code: true },
      { text: " in " },
      { text: "#12", url: "https://a.b/12" },
      { text: " now" }
    ]);
  });

  it("leaves other marks alone", () => {
    expect(inlineParts("Stop a*b [x]")).toEqual([{ text: "Stop a*b [x]" }]);
  });
});

describe("checkReleases", () => {
  const releases = parseChangelog(SAMPLE);

  it("accepts the same releases on both sides", () => {
    expect(checkReleases(releases, [version("v1.1.0"), version("v1.0.0")])).toEqual([]);
  });

  it("reports a tag or a release without the other", () => {
    expect(checkReleases(releases, [version("v1.0.0"), version("v0.9.0")])).toEqual([
      "The changelog has v1.1.0, which has no tag.",
      "The changelog does not have v0.9.0."
    ]);
  });

  it("accepts a release that is being prepared in the working tree", () => {
    expect(checkReleases(releases, [version("next", false), version("v1.0.0")])).toEqual([]);
  });
});
