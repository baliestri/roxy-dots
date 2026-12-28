import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { devNull, tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { extractVersions } from "../scripts/extract-versions.ts";

let root: string;
let repository: string;
let output: string;

const git = (...args: string[]): string =>
  execFileSync("git", ["-C", repository, "-c", "user.name=Test", "-c", "user.email=test@example.com", ...args], {
    encoding: "utf8",
    // The configuration of the machine can sign commits or run hooks.
    env: { ...process.env, GIT_CONFIG_GLOBAL: devNull, GIT_CONFIG_SYSTEM: devNull }
  });
const write = (path: string, content: string): void => {
  mkdirSync(dirname(join(repository, path)), { recursive: true });
  writeFileSync(join(repository, path), content);
};
const commit = (tag?: string): void => {
  git("add", "--all");
  git("commit", "--quiet", "--allow-empty", "--message", tag ?? "change");
  if (tag) git("tag", tag);
};
const read = (path: string): string => readFileSync(join(output, path), "utf8");
const names = (): string[] => (JSON.parse(read("versions.json")) as { name: string }[]).map((version) => version.name);

beforeEach(() => {
  root = mkdtempSync(join(tmpdir(), "roxy-site-"));
  repository = join(root, "repository");
  output = join(root, "versions");
  mkdirSync(repository);
  git("init", "--quiet");
});

afterEach(() => {
  rmSync(root, { recursive: true, force: true });
});

describe("extractVersions", () => {
  it("extracts the files of each release tag", () => {
    write("wiki/Queries.md", "# One");
    write("CHANGELOG.md", "first");
    commit("v1.0.0");
    write("wiki/Queries.md", "# Two");
    write("wiki/diagnostics/ROXY0001.md", "# Rule");
    write("CHANGELOG.md", "second");
    commit("v1.10.0");
    commit("v1.10.0-preview.1");
    commit("nightly");

    extractVersions({ repository, output });

    expect(names()).toEqual(["v1.10.0", "v1.0.0"]);
    expect(read("v1.0.0/wiki/Queries.md")).toBe("# One");
    expect(read("v1.10.0/wiki/Queries.md")).toBe("# Two");
    expect(read("CHANGELOG.md")).toBe("second");
    expect(JSON.parse(read("v1.10.0/files.json"))).toEqual([
      "CHANGELOG.md",
      "wiki/Queries.md",
      "wiki/diagnostics/ROXY0001.md"
    ]);
  });

  it("ignores what is not in a tag, unless asked for the working tree", () => {
    write("wiki/Queries.md", "# One");
    write("CHANGELOG.md", "first");
    commit("v1.0.0");
    write("wiki/Queries.md", "# Changed");
    write("wiki/New.md", "# New");
    write("CHANGELOG.md", "changed");

    extractVersions({ repository, output });
    expect(names()).toEqual(["v1.0.0"]);
    expect(read("CHANGELOG.md")).toBe("first");

    extractVersions({ repository, output, workingTree: true });
    expect(names()).toEqual(["next", "v1.0.0"]);
    expect(read("next/wiki/New.md")).toBe("# New");
    expect(read("next/wiki/Queries.md")).toBe("# Changed");
    expect(read("v1.0.0/wiki/Queries.md")).toBe("# One");
    expect(read("CHANGELOG.md")).toBe("changed");
    expect(JSON.parse(read("next/files.json"))).toContain("wiki/New.md");
  });

  it("removes what an earlier run left behind", () => {
    write("wiki/Queries.md", "# One");
    write("CHANGELOG.md", "first");
    commit("v1.0.0");
    extractVersions({ repository, output, workingTree: true });
    extractVersions({ repository, output });
    expect(existsSync(join(output, "next"))).toBe(false);
  });

  it("fails without release tags", () => {
    write("wiki/Queries.md", "# One");
    commit();
    expect(() => extractVersions({ repository, output })).toThrow("fetch the tags");
  });

  it("fails for a release without a wiki", () => {
    write("CHANGELOG.md", "first");
    commit("v1.0.0");
    expect(() => extractVersions({ repository, output })).toThrow("v1.0.0 has no wiki/");
  });
});
