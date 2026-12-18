/**
 * Fails the build when a colour set leaves a colour out, or a listed pair is under
 * WCAG 2.2 AA (dark mode spec, decision 5). Run by `npm run contrast`.
 */
import { readFileSync } from "node:fs";
import { checkPairs, findMissing, readColourSets } from "./contrast.mjs";

const cssPath = new URL("../src/index.css", import.meta.url);
const pairsPath = new URL("./contrast-pairs.json", import.meta.url);
const cssText = readFileSync(cssPath, "utf8");
const pairsText = readFileSync(pairsPath, "utf8");
const pairs = JSON.parse(pairsText);

const missing = findMissing(cssText);
const sets = readColourSets(cssText);
const failures = checkPairs(sets, pairs);
const problems = [...missing, ...failures];

if (problems.length > 0) {
  console.error(`Contrast check failed, ${problems.length} problem(s):`);
  for (const problem of problems) {
    console.error(`  ${problem}`);
  }
  process.exit(1);
}

console.log(
  "Contrast check: every listed pair passes in light, dark and the band.",
);
