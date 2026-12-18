/**
 * Reads the colour sets in index.css and checks colour pairs against WCAG 2.2 AA
 * (dark mode spec, decision 5).
 */

const notColours = ["--radius"];
const takenFromThePage = ["--header-line"];
const sixDigitHex = /^#([0-9a-f]{6})$/i;

/** The variables in the block whose line starts with `selector {`; empty when there's no such block. */
function readBlock(cssText, selector) {
  const variables = new Map();
  const lines = cssText.split(/\r?\n/);
  const start = lines.findIndex((line) => line.startsWith(`${selector} {`));
  if (start === -1) {
    return variables;
  }
  for (const line of lines.slice(start + 1)) {
    if (line.startsWith("}")) {
      break;
    }
    const match = /^\s*(--[\w-]+):\s*(.+?);\s*$/.exec(line);
    if (match !== null) {
      variables.set(match[1], match[2]);
    }
  }
  return variables;
}

/** The colours a part sees: light from `:root`, and dark and the band with their block laid over `:root`. */
export function readColourSets(cssText) {
  const light = readBlock(cssText, ":root");
  const dark = new Map([...light, ...readBlock(cssText, ".dark")]);
  const ink = new Map([...light, ...readBlock(cssText, ".ink")]);
  return { light, dark, ink };
}

/** Every `:root` variable that `.dark` or `.ink` leaves out, apart from the agreed exceptions. */
export function findMissing(cssText) {
  const root = readBlock(cssText, ":root");
  const rules = [
    { selector: ".dark", exceptions: notColours },
    { selector: ".ink", exceptions: [...notColours, ...takenFromThePage] },
  ];
  const missing = [];
  for (const rule of rules) {
    const block = readBlock(cssText, rule.selector);
    for (const name of root.keys()) {
      const isException = rule.exceptions.includes(name);
      if (!isException && !block.has(name)) {
        missing.push(`${rule.selector} has no ${name}`);
      }
    }
  }
  return missing;
}

function channelsOf(colour) {
  const match = sixDigitHex.exec(colour);
  if (match === null) {
    throw new Error(
      `"${colour}" isn't a six-digit hex colour, the only kind the contrast check reads.`,
    );
  }
  const digits = match[1];
  return [0, 2, 4].map((at) => parseInt(digits.slice(at, at + 2), 16));
}

function toLinear(channel) {
  const share = channel / 255;
  if (share <= 0.04045) {
    return share / 12.92;
  }
  return ((share + 0.055) / 1.055) ** 2.4;
}

function luminanceOf(colour) {
  const [red, green, blue] = channelsOf(colour).map(toLinear);
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

/** WCAG's contrast ratio of two hex colours, the same in either order. */
export function contrastRatio(colourA, colourB) {
  const luminanceA = luminanceOf(colourA);
  const luminanceB = luminanceOf(colourB);
  const lighter = Math.max(luminanceA, luminanceB);
  const darker = Math.min(luminanceA, luminanceB);
  return (lighter + 0.05) / (darker + 0.05);
}

/** The colour seen when `colour` at `alpha` sits over `behind`, as uppercase hex. */
export function mixOver(colour, alpha, behind) {
  const top = channelsOf(colour);
  const back = channelsOf(behind);
  const mixed = top.map((value, index) =>
    Math.round(value * alpha + back[index] * (1 - alpha)),
  );
  const digits = mixed.map((value) => value.toString(16).padStart(2, "0"));
  return `#${digits.join("").toUpperCase()}`;
}

function valueIn(set, setName, name) {
  const value = set.get(name);
  if (value === undefined) {
    throw new Error(`${setName} has no ${name}, which the pairs list uses.`);
  }
  return value;
}

function backgroundIn(set, setName, on) {
  if (typeof on === "string") {
    return { label: on, value: valueIn(set, setName, on) };
  }
  const top = valueIn(set, setName, on.colour);
  const behind = valueIn(set, setName, on.over);
  return {
    label: `${on.colour} at ${on.alpha} over ${on.over}`,
    value: mixOver(top, on.alpha, behind),
  };
}

/** One message for each pair, in each set it names, whose unrounded ratio is under its minimum. */
export function checkPairs(sets, pairs) {
  const failures = [];
  for (const pair of pairs) {
    for (const setName of pair.in) {
      const set = sets[setName];
      const colour = valueIn(set, setName, pair.colour);
      const background = backgroundIn(set, setName, pair.on);
      const ratio = contrastRatio(colour, background.value);
      if (ratio < pair.min) {
        failures.push(
          `${setName}: ${pair.colour} (${colour}) on ${background.label} (${background.value}) is ${ratio.toFixed(2)}:1, needs ${pair.min}:1 (${pair.where})`,
        );
      }
    }
  }
  return failures;
}
