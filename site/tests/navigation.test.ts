import { describe, expect, it } from "vitest";
import { buildNavigation, checkNavigation, neighbors, pageInVersion, pageTitle } from "../src/lib/navigation.ts";

const page = (slug: string, title = slug): { slug: string; title: string } => ({ slug, title });

function declaredSlugs(): string[] {
  const missing = checkNavigation(new Map([["next", []]]));
  return missing.map((message) => message.split(" ")[0] ?? "");
}

describe("pageTitle", () => {
  it("reads the first heading without its marks", () => {
    expect(pageTitle("# The `World`\n\nText", "a")).toBe("The World");
  });

  it("fails for a page that does not start with one", () => {
    expect(() => pageTitle("Text\n\n# Late", "v1.0.0/queries")).toThrow("v1.0.0/queries does not start with a title");
  });
});

describe("buildNavigation", () => {
  it("keeps the declared order and leaves out what the version does not have", () => {
    const groups = buildNavigation([page("resources"), page("queries", "Queries"), page("")]);
    expect(groups.map((group) => group.label)).toEqual(["Core"]);
    expect(groups[0]?.items.map((item) => item.slug)).toEqual(["queries", "resources"]);
    expect(groups[0]?.items[0]).toMatchObject({ title: "Queries", children: [] });
  });

  it("puts the diagnostics under their page, by identifier", () => {
    const groups = buildNavigation([
      page("diagnostics/roxy0101", "ROXY0101: B"),
      page("diagnostics"),
      page("diagnostics/roxy0008", "ROXY0008: A")
    ]);
    expect(groups[0]?.items[0]?.children.map((item) => item.title)).toEqual(["ROXY0008: A", "ROXY0101: B"]);
  });
});

describe("checkNavigation", () => {
  const all = declaredSlugs();

  it("accepts versions that have only some of the pages", () => {
    const versions = new Map([
      ["v1.0.0", ["", "queries"]],
      ["next", all]
    ]);
    expect(checkNavigation(versions)).toEqual([]);
  });

  it("reports a page that is not declared", () => {
    expect(checkNavigation(new Map([["v1.0.0", [...all, "surprise"]]]))).toEqual([
      "v1.0.0/surprise is not in the navigation."
    ]);
  });

  it("reports a declared page that no version has, when the working tree is one of them", () => {
    const slugs = all.filter((slug) => slug !== "jobs");
    expect(checkNavigation(new Map([["next", slugs]]))).toEqual(["jobs is in the navigation, but no version has it."]);
  });

  it("accepts a page that waits for its release", () => {
    expect(checkNavigation(new Map([["v1.0.0", all.filter((slug) => slug !== "jobs")]]))).toEqual([]);
  });
});

describe("neighbors", () => {
  const groups = buildNavigation([
    page("queries"),
    page("resources"),
    page("jobs"),
    page("diagnostics"),
    page("diagnostics/roxy0001")
  ]);

  it("crosses groups and skips the pages that are not there", () => {
    expect(neighbors(groups, "resources")).toMatchObject({ previous: { slug: "queries" }, next: { slug: "jobs" } });
    expect(neighbors(groups, "queries").previous).toBeUndefined();
  });

  it("does not walk from rule to rule", () => {
    expect(neighbors(groups, "diagnostics").next).toBeUndefined();
    expect(neighbors(groups, "diagnostics/roxy0001")).toEqual({ previous: undefined, next: undefined });
  });
});

describe("pageInVersion", () => {
  it("keeps the page when the version has it, and goes to the index otherwise", () => {
    expect(pageInVersion("jobs", new Set(["", "jobs"]))).toBe("jobs");
    expect(pageInVersion("jobs", new Set(["", "queries"]))).toBe("");
  });
});
