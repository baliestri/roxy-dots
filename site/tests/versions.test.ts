import { describe, expect, it } from "vitest";
import { isReleaseTag, newestRelease, sortVersions, type Version } from "../src/lib/versions.ts";

const release = (name: string): Version => ({ name, date: "2026-01-01", released: true });
const next: Version = { name: "next", date: "2026-01-01", released: false };

describe("isReleaseTag", () => {
  it.each(["v1.0.0", "v0.1.0", "v12.34.56"])("accepts %s", (tag) => {
    expect(isReleaseTag(tag)).toBe(true);
  });

  it.each(["1.0.0", "v1.0", "v1.0.0-preview.1", "v01.0.0", "release/v1.0.0", "next"])("rejects %s", (tag) => {
    expect(isReleaseTag(tag)).toBe(false);
  });
});

describe("sortVersions", () => {
  it("orders by number, newest first", () => {
    const sorted = sortVersions(["v1.9.0", "v1.10.0", "v2.0.0", "v1.9.10", "v1.9.9"].map(release));
    expect(sorted.map((version) => version.name)).toEqual(["v2.0.0", "v1.10.0", "v1.9.10", "v1.9.9", "v1.9.0"]);
  });

  it("puts what was not released first", () => {
    expect(sortVersions([release("v1.0.0"), next]).map((version) => version.name)).toEqual(["next", "v1.0.0"]);
  });

  it("does not change its argument", () => {
    const versions = [release("v1.0.0"), release("v1.1.0")];
    sortVersions(versions);
    expect(versions[0]?.name).toBe("v1.0.0");
  });
});

describe("newestRelease", () => {
  it("never returns what was not released", () => {
    expect(newestRelease([next, release("v1.0.0"), release("v1.2.0")]).name).toBe("v1.2.0");
  });

  it("fails without a release", () => {
    expect(() => newestRelease([next])).toThrow("no released version");
  });
});
