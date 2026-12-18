import grabFoodLogo from "@/assets/grabfood-logo.png";

const names: Record<string, string> = {
  grab: "GrabFood",
};

const logos: Record<string, string> = {
  grab: grabFoodLogo,
};

/** The API sends a platform's code; only the page names it, and shows an unknown code as it is. */
export function platformName(code: string) {
  const name = names[code];
  if (name === undefined) {
    return code;
  }
  return name;
}

/** The platform's own logo, unchanged from its brand centre (screens spec, Order panel). */
export function platformLogo(code: string): string | undefined {
  return logos[code];
}
