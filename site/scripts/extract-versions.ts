import { execFileSync } from "node:child_process";
import { cpSync, existsSync, mkdirSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { parseArgs } from "node:util";
import { isReleaseTag, newestRelease, NEXT, sortVersions, type Version } from "../src/lib/versions.ts";

export interface ExtractOptions {
  repository: string;
  /** Deleted and created again. */
  output: string;
  /** Adds the files on disk as a version that was not released, and takes the changelog from them. */
  workingTree?: boolean;
}

/** Writes the wiki of every release, the list of versions, and the newest changelog into a folder. */
export function extractVersions({ repository, output, workingTree = false }: ExtractOptions): Version[] {
  const git = (...args: string[]): string =>
    execFileSync("git", ["-C", repository, ...args], { encoding: "utf8", maxBuffer: 64 * 1024 * 1024 });
  const paths = (...args: string[]): string[] =>
    git(...args)
      .split("\0")
      .filter(Boolean)
      .toSorted();

  const tags = git("tag", "--list").split("\n").filter(isReleaseTag);
  if (tags.length === 0) {
    throw new Error(
      "There are no release tags. In a shallow clone, fetch the tags first: git fetch --tags --unshallow"
    );
  }

  rmSync(output, { recursive: true, force: true });
  mkdirSync(output, { recursive: true });

  const describeFiles = (version: string, files: string[]): void => {
    if (!files.some((file) => file.startsWith("wiki/"))) {
      throw new Error(`${version} has no wiki/.`);
    }

    mkdirSync(join(output, version), { recursive: true });
    writeFileSync(join(output, version, "files.json"), JSON.stringify(files));
  };

  const versions: Version[] = [];
  for (const tag of tags) {
    describeFiles(tag, paths("ls-tree", "-r", "-z", "--name-only", tag));
    const archive = join(output, `${tag}.tar`);
    git("archive", "--output", archive, tag, "wiki");
    execFileSync("tar", ["-xf", archive, "-C", join(output, tag)]);
    rmSync(archive);
    versions.push({ name: tag, date: git("log", "-1", "--format=%cs", tag).trim(), released: true });
  }

  if (workingTree) {
    const files = paths("ls-files", "-z", "--cached", "--others", "--exclude-standard").filter((file) =>
      existsSync(join(repository, file))
    );
    describeFiles(NEXT, files);
    cpSync(join(repository, "wiki"), join(output, NEXT, "wiki"), { recursive: true });
    versions.push({ name: NEXT, date: new Date().toISOString().slice(0, 10), released: false });
    cpSync(join(repository, "CHANGELOG.md"), join(output, "CHANGELOG.md"));
  } else {
    writeFileSync(join(output, "CHANGELOG.md"), git("show", `${newestRelease(versions).name}:CHANGELOG.md`));
  }

  const sorted = sortVersions(versions);
  writeFileSync(join(output, "versions.json"), `${JSON.stringify(sorted, undefined, 2)}\n`);
  return sorted;
}

if (import.meta.main) {
  const { values } = parseArgs({ options: { "working-tree": { type: "boolean", default: false } } });
  const versions = extractVersions({
    repository: fileURLToPath(new URL("../../", import.meta.url)),
    output: fileURLToPath(new URL("../.versions/", import.meta.url)),
    workingTree: values["working-tree"]
  });
  console.log(`Extracted ${versions.map((version) => version.name).join(", ")}.`);
}
