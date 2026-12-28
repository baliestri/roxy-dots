import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { checkSite } from "../scripts/check-links.ts";

const SITE = "https://roxy.example.com";
let folder: string;

const write = (path: string, content: string): void => {
  mkdirSync(dirname(join(folder, path)), { recursive: true });
  writeFileSync(join(folder, path), content);
};
const check = (): string[] => checkSite(folder, SITE);

beforeEach(() => {
  folder = mkdtempSync(join(tmpdir(), "roxy-links-"));
  write("index.html", '<h1 id="top">Home</h1>');
  write("docs/queries.html", '<h2 id="lookups">Lookups</h2>');
  write("logo.png", "");
});

afterEach(() => {
  rmSync(folder, { recursive: true, force: true });
});

describe("checkSite", () => {
  it("accepts pages, anchors, files, and external addresses", () => {
    write(
      "docs.html",
      `<link rel="canonical" href="${SITE}/docs"><img src="/logo.png"><h2 id="a">A</h2>
       <a href="/">1</a><a href="/#top">2</a><a href="/docs/queries#lookups">3</a><a href="#a">4</a><a href="#">5</a>
       <a href="https://example.com/missing">6</a><a href="mailto:a@example.com">7</a>`
    );
    expect(check()).toEqual([]);
  });

  it.each([
    ["a page", '<a href="/docs/missing">x</a>', "docs.html: /docs/missing does not exist"],
    ["a folder", '<a href="/docs/">x</a>', "docs.html: /docs/ does not exist"],
    ["an anchor", '<a href="/docs/queries#gone">x</a>', "docs.html: /docs/queries has no #gone"],
    ["an anchor of the page", '<a href="#gone">x</a>', "docs.html: /docs has no #gone"],
    ["an image", '<img src="/gone.png">', "docs.html: /gone.png does not exist"],
    ["a canonical address", `<link rel="canonical" href="${SITE}/gone">`, "docs.html: /gone does not exist"],
    ["a preview image", `<meta property="og:image" content="${SITE}/gone.png">`, "docs.html: /gone.png does not exist"]
  ])("reports %s that does not exist", (_, html, message) => {
    write("docs.html", html);
    expect(check()).toEqual([message]);
  });

  it("reports an address of the sitemap that does not exist or is not canonical", () => {
    write("docs/v1.html", `<link rel="canonical" href="${SITE}/docs/queries">`);
    write("sitemap.xml", `<urlset><loc>${SITE}/docs/v1</loc><loc>${SITE}/gone</loc></urlset>`);
    expect(check()).toEqual(["sitemap.xml: /docs/v1 is not a canonical address", "sitemap.xml: /gone does not exist"]);
  });
});
