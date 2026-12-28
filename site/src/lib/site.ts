/** What several pages of the site link to or repeat. */
export const SITE = {
  name: "Roxy DOTS",
  description: "A data-oriented ECS runtime for .NET, independent of any engine, renderer, or game loop.",
  repository: "https://github.com/baliestri/roxy-dots",
  package: "https://www.nuget.org/packages/Roxy.Entities",
  samples: "https://baliestri.github.io/roxy-dots-samples/"
} as const;

const LONG_DATE = new Intl.DateTimeFormat("en-US", { dateStyle: "long", timeZone: "UTC" });

/** Writes a date such as `2026-12-23` as `December 23, 2026`. */
export function longDate(date: string): string {
  return LONG_DATE.format(new Date(`${date}T00:00:00Z`));
}
