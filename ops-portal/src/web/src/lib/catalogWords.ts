const whoFixesWords: Record<string, string> = {
  engineering: "Engineering",
  merchant: "Merchant",
  support: "Support",
};

/** The catalog's `whoFixes` code as the responsible team (PRD CAT-1). */
export function whoFixesWord(code: string) {
  const word = whoFixesWords[code];
  if (word === undefined) {
    return code;
  }
  return word;
}
