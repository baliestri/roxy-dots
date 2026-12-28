import { describe, expect, it } from "vitest";
import { docPath, pageSlug, resolveWikiLink, toNewestLinks } from "../src/lib/routes.ts";

const files = new Set([
  "README.md",
  "tests/Smoke/Smoke.csproj",
  "wiki/Home.md",
  "wiki/Queries.md",
  "wiki/Diagnostics.md",
  "wiki/diagnostics/ROXY0008.md"
]);
const link = (url: string, from = "wiki/Queries.md", version = "v1.2.0"): string | undefined =>
  resolveWikiLink({ url, from, version, files });

describe("pageSlug", () => {
  it("uses the path in lowercase, without the extension", () => {
    expect(pageSlug("Command-Buffers.md")).toBe("command-buffers");
    expect(pageSlug("diagnostics/ROXY0008.md")).toBe("diagnostics/roxy0008");
  });

  it("makes Home the index of a version", () => {
    expect(pageSlug("Home.md")).toBe("");
  });
});

describe("docPath", () => {
  it("names the version when there is one", () => {
    expect(docPath("queries", "v1.2.0")).toBe("/docs/v1.2.0/queries");
    expect(docPath("", "v1.2.0")).toBe("/docs/v1.2.0");
  });

  it("omits the version for the newest", () => {
    expect(docPath("queries")).toBe("/docs/queries");
    expect(docPath("")).toBe("/docs");
  });
});

describe("resolveWikiLink", () => {
  it("leaves external links and anchors of the same page alone", () => {
    expect(link("https://example.com/a.md")).toBeUndefined();
    expect(link("mailto:someone@example.com")).toBeUndefined();
    expect(link("#change-filters")).toBeUndefined();
  });

  it("keeps the version and the anchor", () => {
    expect(link("Diagnostics.md#errors")).toBe("/docs/v1.2.0/diagnostics#errors");
    expect(link("./Diagnostics.md")).toBe("/docs/v1.2.0/diagnostics");
  });

  it("resolves from the folder of the page", () => {
    expect(link("diagnostics/ROXY0008.md", "wiki/Diagnostics.md")).toBe("/docs/v1.2.0/diagnostics/roxy0008");
    expect(link("../Queries.md#lookups", "wiki/diagnostics/ROXY0008.md")).toBe("/docs/v1.2.0/queries#lookups");
  });

  it("sends Home to the index of the version", () => {
    expect(link("Home.md")).toBe("/docs/v1.2.0");
  });

  it("sends other files to GitHub, at the tag", () => {
    expect(link("../README.md#samples")).toBe("https://github.com/baliestri/roxy-dots/blob/v1.2.0/README.md#samples");
    expect(link("../tests/Smoke")).toBe("https://github.com/baliestri/roxy-dots/tree/v1.2.0/tests/Smoke");
  });

  it("uses develop on GitHub for what was not released", () => {
    expect(link("../README.md", "wiki/Queries.md", "next")).toBe(
      "https://github.com/baliestri/roxy-dots/blob/develop/README.md"
    );
  });

  it("fails for a file the version does not have", () => {
    expect(() => link("Snapshots.md")).toThrow("wiki/Queries.md of v1.2.0 links to Snapshots.md, which does not exist");
  });
});

describe("toNewestLinks", () => {
  it("removes only the version it is given", () => {
    const html =
      '<a href="/docs/v1.2.0/queries#a">a</a><a href="/docs/v1.2.0">b</a><a href="/docs/v1.2.0#c">c</a><a href="/docs/v1.2.01/x">d</a><code>/docs/v1.2.0/x</code>';
    expect(toNewestLinks(html, "v1.2.0")).toBe(
      '<a href="/docs/queries#a">a</a><a href="/docs">b</a><a href="/docs#c">c</a><a href="/docs/v1.2.01/x">d</a><code>/docs/v1.2.0/x</code>'
    );
  });
});
