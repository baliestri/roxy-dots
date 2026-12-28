import type { APIRoute } from "astro";
import { loadDocs, newest, pagePath } from "../lib/docs.ts";

/** Lists only canonical addresses: every page of the newest release, and the ones that only older releases have. */
export const GET: APIRoute = async ({ site }) => {
  const released = (await loadDocs()).filter((version) => version.released);
  const latest = released.find((version) => version.name === newest.name);
  const pages = released.flatMap((version) =>
    [...version.pages.keys()]
      .filter((slug) => version === latest || !latest?.pages.has(slug))
      .map((slug) => pagePath(slug, version.name))
  );
  const addresses = ["/", "/changelog", ...pages].map((path) => new URL(path, site).href);
  const body = `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
${addresses.map((address) => `  <url><loc>${address}</loc></url>`).join("\n")}
</urlset>
`;
  return new Response(body, { headers: { "Content-Type": "application/xml" } });
};
