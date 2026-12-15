const names: Record<string, string> = {
  grab: "GrabFood",
};

/** The API sends a platform's code; only the page names it, and shows an unknown code as it is. */
export function platformName(code: string) {
  const name = names[code];
  if (name === undefined) {
    return code;
  }
  return name;
}
