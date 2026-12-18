import { test } from "node:test";
import assert from "node:assert/strict";
import {
  checkPairs,
  contrastRatio,
  findMissing,
  mixOver,
  readColourSets,
} from "./contrast.mjs";

test("contrastRatio gives 21 for white on black", () => {
  const ratio = contrastRatio("#FFFFFF", "#000000");
  assert.equal(ratio.toFixed(2), "21.00");
});

test("contrastRatio is the same both ways", () => {
  const forward = contrastRatio("#3B5BDB", "#FFFFFF");
  const backward = contrastRatio("#FFFFFF", "#3B5BDB");
  assert.equal(forward, backward);
});

test("a ratio just under the minimum fails, though it rounds to it", () => {
  const ratio = contrastRatio("#777777", "#FFFFFF");
  assert.ok(ratio < 4.5);
  assert.equal(ratio.toFixed(1), "4.5");
});

test("contrastRatio refuses a colour that isn't hex", () => {
  assert.throws(() => contrastRatio("oklch(0.5 0 0)", "#FFFFFF"), /oklch/);
});

test("mixOver blends by alpha", () => {
  assert.equal(mixOver("#FFFFFF", 0.5, "#000000"), "#808080");
});

test("readColourSets lays .dark over :root", () => {
  const css = [
    ":root {",
    "  --radius: 0.625rem;",
    "  --card: #FFFFFF;",
    "}",
    ".dark {",
    "  --card: #1F2937;",
    "}",
  ].join("\n");

  const sets = readColourSets(css);

  assert.equal(sets.dark.get("--card"), "#1F2937");
  assert.equal(sets.dark.get("--radius"), "0.625rem");
  assert.equal(sets.light.get("--card"), "#FFFFFF");
});

test("findMissing names a colour .dark leaves out, and skips the exceptions", () => {
  const css = [
    ":root {",
    "  --radius: 0.625rem;",
    "  --card: #FFFFFF;",
    "  --selection: #F7F9FF;",
    "  --header-line: transparent;",
    "}",
    ".dark {",
    "  --card: #1F2937;",
    "  --header-line: #374151;",
    "}",
    ".ink {",
    "  --card: #1F2937;",
    "  --selection: #F7F9FF;",
    "}",
  ].join("\n");

  assert.deepEqual(findMissing(css), [".dark has no --selection"]);
});

test("checkPairs reports a pair under its minimum, with both colours", () => {
  const css = [":root {", "  --a: #777777;", "  --b: #FFFFFF;", "}"].join("\n");
  const pairs = [
    { colour: "--a", on: "--b", min: 4.5, in: ["light"], where: "Test" },
  ];

  const failures = checkPairs(readColourSets(css), pairs);

  assert.equal(failures.length, 1);
  assert.match(
    failures[0],
    /light: --a \(#777777\) on --b \(#FFFFFF\) is 4\.48:1, needs 4\.5:1/,
  );
});

test("checkPairs mixes a see-through background first", () => {
  const css = [
    ":root {",
    "  --fg: #000000;",
    "  --input: #FFFFFF;",
    "  --card: #000000;",
    "}",
  ].join("\n");
  const pairs = [
    {
      colour: "--fg",
      on: { colour: "--input", alpha: 0.5, over: "--card" },
      min: 7,
      in: ["light"],
      where: "Test",
    },
  ];

  const failures = checkPairs(readColourSets(css), pairs);

  assert.equal(failures.length, 1);
  assert.match(failures[0], /#808080/);
});
