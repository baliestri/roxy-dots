/** A version of the documentation, as `scripts/extract-versions.ts` describes it in `versions.json`. */
export interface Version {
  /** The tag, such as `v1.3.0`, or {@link NEXT}. */
  name: string;
  /** The day of the release, such as `2026-12-23`. */
  date: string;
  released: boolean;
}

/** The name of the files on disk when they are shown as one more version. */
export const NEXT = "next";

const RELEASE_TAG = /^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$/;

function parseRelease(tag: string): [number, number, number] | undefined {
  const match = RELEASE_TAG.exec(tag);
  return match ? [Number(match[1]), Number(match[2]), Number(match[3])] : undefined;
}

/** Whether the tag is a release. The rule is the one of `release.yml`. */
export function isReleaseTag(tag: string): boolean {
  return RELEASE_TAG.test(tag);
}

/** Returns the versions from the newest to the oldest. What was not released comes first. */
export function sortVersions(versions: readonly Version[]): Version[] {
  return versions.toSorted((left, right) => {
    const a = parseRelease(left.name);
    const b = parseRelease(right.name);
    if (!a || !b) {
      return Number(Boolean(a)) - Number(Boolean(b));
    }

    return b[0] - a[0] || b[1] - a[1] || b[2] - a[2];
  });
}

export function newestRelease(versions: readonly Version[]): Version {
  const newest = sortVersions(versions).find((version) => version.released);
  if (!newest) {
    throw new Error("There is no released version.");
  }

  return newest;
}
