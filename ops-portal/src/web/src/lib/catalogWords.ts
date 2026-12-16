const whoFixesWords: Record<string, string> = {
  engineering: "Engineering",
  merchant: "The merchant",
  support: "Support",
};

const rerunWords: Record<string, string> = {
  rerunNow: "Can be re-run now",
  fixFirst: "Fix the cause first, then re-run",
  escalate: "Don't re-run. Escalate to engineering",
};

function wordFor(words: Record<string, string>, code: string) {
  const word = words[code];
  if (word === undefined) {
    return code;
  }
  return word;
}

/** The catalog's `whoFixes` code in words (PRD CAT-1). */
export function whoFixesWord(code: string) {
  return wordFor(whoFixesWords, code);
}

/** The catalog's `rerun` code in words (PRD CAT-1). */
export function rerunWord(code: string) {
  return wordFor(rerunWords, code);
}
