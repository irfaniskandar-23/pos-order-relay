# Ops portal dark mode

The ops page is light only. This spec adds a dark mode that a support agent picks in the header, and decides how every colour stays readable in both modes. It reverses the [redesign spec](2026-12-17-portal-redesign-design.md#goals-non-goals-anti-goals)'s "no dark mode for the page".

## Why

- The owner wants it now, in M5. People who keep their computer dark get a bright white page, at night included.
- **Nothing on the page asks "light or dark?" today, so the parts disagree.** shadcn's toast asks `next-themes` (`components/ui/sonner.tsx`). Nothing answers, so it falls back to "system" and followed a dark computer onto the light page, where its text was unreadable. The orders page now forces it to `theme="light"` ([OrdersScreen.tsx](../../../../ops-portal/src/web/src/screens/OrdersScreen.tsx)).
- **The class `.dark` already means something else.** The header and the landing band put `dark` on themselves to get their ink ([Header.tsx](../../../../ops-portal/src/web/src/components/Header.tsx), [LandingScreen.tsx](../../../../ops-portal/src/web/src/screens/LandingScreen.tsx)). Its block in [`index.css`](../../../../ops-portal/src/web/src/index.css) covers only what those two use: it leaves out `--selection` and all eleven status colours.

## Goals, non-goals, anti-goals

- **Goals:**
  - A support agent switches between light and dark with one click in the header, and the whole page follows: cards, table, filters, menus, the order panel, dialogs and the toast.
  - Every word, edge, outline and meaningful icon passes WCAG 2.2 AA in both modes ([NFR-8](../../../product/prd.md#77-non-functional-requirements)), and the build proves it.
- **Non-goals:** no high-contrast mode, no pick saved on the account, no new screen, no change to the landing page's look.
- **Anti-goals:**
  - A word that's harder to read in dark than in light.
  - A colour that means something different in each mode. Blue, amber, green and red keep their statuses.
  - The header or the landing band changing in light mode.

## Constraints

- **shadcn's rules** ([skill](../../../../ops-portal/src/web/.claude/skills/shadcn/SKILL.md)): components name theme variables, never raw colours, and never add manual `dark:` colour overrides ([styling rule](../../../../ops-portal/src/web/.claude/skills/shadcn/rules/styling.md)).
- **Demo scale:** nothing stored or served by the API, and nothing that wakes the database ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)).
- **No new npm package.** `next-themes` is already a dependency, added with shadcn's toast.
- **Plain words** for support staff in Malaysia ([CLAUDE.md](../../../../CLAUDE.md#rules), rule 5).

## Approaches

How the dark colours are made, chosen by the owner on 2026-12-18:

- **Chosen: hand-pick each dark colour,** as the redesign did for light, and prove each with the contrast check ([decision 5](#5-proof-a-contrast-check-in-the-build-and-a-walk-through-in-chrome)). Every colour is chosen on purpose, and it starts from the header's ink, which the owner already approved.
- **Rejected: shadcn's stock dark colours plus our missing 12.** This saves about 15 grey values, but they're shadcn's zero-chroma greys, the look the redesign removed, so dark would read as another product.
- **Rejected: compute dark from light in CSS** by flipping lightness. A flipped colour isn't sure to pass, so the check would fail on values nobody chose, and `index.css` gets harder to read.

## Decisions

Each is marked as the owner's choice or Claude's call. The owner settled theirs one at a time on 2026-12-18.

### 1. A moon button in the header picks the mode

```
◆ Order Relay  Ops      Malaysia time (UTC+8)   v1.4.0   [☾]   (NA  name@…  Admin ▾)
                                                          └ one click: light ⇄ dark
```

- **The owner's choice:** a small moon button in the header, on the right before the account button. One click switches between light and dark. There's no menu and no "Match my computer" choice, so the switch stays easy.
  - **Rejected:** the choices inside the account menu. They'd be hidden behind the account, and the no-access screen's header has no account menu.
  - **Rejected:** a menu with Light, Dark and Match my computer, the first build. Every switch took two clicks.
- **The owner's choice:** until someone clicks, the page is light, whatever the computer is set to. The first click stores dark, and the page keeps the pick from then on.
  - **Rejected:** following the computer until the first click.
- **Claude's calls:**
  - **The pick is kept in this browser** (`localStorage`), never on the account. Nothing is built on the server, and nothing wakes the database.
  - **The button shows Lucide's `Moon` while the page is light and `Sun` while it's dark:** the icon is the mode a click switches to, and the moon the owner asked for is what most people see. It's an outline icon button, like the account pill. Its screen-reader name says what a click does: "Switch to dark mode" or "Switch to light mode". The icon has no size class ([icons rule](../../../../ops-portal/src/web/.claude/skills/shadcn/rules/icons.md)), so shadcn's sample isn't copied as is.
  - **It appears wherever the header does:** the orders page and the no-access screen. The landing page has no button, because it looks the same in both modes ([decision 3](#3-the-band-gets-its-own-class-ink-and-dark-means-dark-mode-only)).
  - **It follows the React rules** ([ops-portal/CLAUDE.md](../../../../ops-portal/CLAUDE.md#rules-1), rules 2 and 3): the two screens read the mode with `next-themes`' `useTheme` and pass it to `Header`, which passes it to the button. The button only draws from its props: it gets `resolvedTheme`, what's showing, and calls `setTheme` with the other mode.
- **The mode comes from `next-themes`** (Claude's call). Its `ThemeProvider` wraps the whole page in `main.tsx` with `attribute="class"`, `defaultTheme="light"`, `enableSystem={false}` and `disableTransitionOnChange`. `enableSystem` is written out because `next-themes` turns it on by default.
  - **Why:** shadcn's toast already reads the mode through it, so one mode reaches every part. It keeps the pick in `localStorage` under the key `theme`, keeps tabs in step, and sets the browser's `color-scheme` ([next-themes](https://github.com/pacocoursey/next-themes)). Its README answers "Can I use this package with Gatsby or CRA?" with "Yes, starting from the 0.3.0 version", so it isn't tied to Next.js.
  - **Rejected:** shadcn's [Vite recipe](https://ui.shadcn.com/docs/dark-mode/vite), its own `ThemeProvider` of about 50 lines. It would be a second mode system beside the one the toast reads.
- **No flash on load.** `next-themes` avoids a flash by adding a script to Next.js's `<head>`, which a Vite page doesn't have. So a small script, `public/mode.js`, loads first in `index.html`'s `<head>`, from [Tailwind's dark mode page](https://tailwindcss.com/docs/dark-mode). Before the page draws, it puts `dark` on `<html>` when the stored pick is `dark`, read from the same `theme` key that `next-themes` writes. Anything else leaves the page light. It's plain JavaScript in `public/`, which Vite serves and copies as it is ([Vite: the `public` directory](https://vite.dev/guide/assets#the-public-directory)): a TypeScript file would be built into a module, and a module runs after the first paint. As a file, it also works under a future Content-Security-Policy that blocks inline scripts.
- **The toast follows the mode.** `theme="light"` comes off the `Toaster` in `OrdersScreen.tsx`, and `sonner.tsx` takes the mode from `next-themes` as shadcn wrote it.

### 2. Hand-picked dark colours

The owner chose to hand-pick each colour. The values below are Claude's starting set, and every pair the check lists passed on 2026-12-18. The builder may tune them while the check and the Chrome walk pass.

- **Soft white, not pure white,** for text on dark: pure white glows and bleeds into the dark around it ([web.dev](https://web.dev/articles/prefers-color-scheme)).
- **Lighter means nearer:** header (darkest), then the page, cards, and lightest for menus, the order panel and dialogs (`--popover`). Shadows barely show on dark, so the order of lightness says what sits on top.
- **A status keeps its colour and meaning, and turns around:** a deep tint with light text, instead of a pale tint with dark text.
- **Every variable `:root` defines is defined in `.dark` too,** so no colour quietly keeps its light value, as `--selection` would today.

| Variable | Light (today) | Dark | Used for |
|---|---|---|---|
| `--background` | `#F6F7F9` | `#171F2E` | The page floor, one step lighter than the header's `#111827` |
| `--card` | `#FFFFFF` | `#1F2937` | Strip, cards, table |
| `--popover` | `#FFFFFF` | `#273246` | Menus, the order panel, dialogs, the toast |
| `--foreground` and the other `*-foreground` text colours | `#111827` | `#E8EAEE` | Text: 13.71:1 on the floor, 10.69:1 on menus |
| `--muted-foreground` | `#4B5563` | `#A7B0BD` | Hints and labels: 5.64:1 or more on every surface |
| `--primary`, `--ring` | `#3B5BDB` | `#8EA2FB` | Selection and focus outlines, main buttons, blue text: 4.98:1 or more |
| `--primary-foreground` | `#FFFFFF` | `#111827` | Text on a main button: 7.36:1 |
| `--selection` | `#F7F9FF` | `#1D2847` | The fill of a selected card, a set filter, the open row, the picked menu item |
| `--secondary`, `--muted`, `--accent` | `#F3F4F6` | `#2A3548` | Hover, disabled fills, ghost buttons |
| `--destructive` | `#B42318` | `#F97066` | Red text: 4.62:1 on menus, 5.93:1 on the floor |
| `--border` | `#EEF0F3` | `#2E384A` | Panel edges, which only group content |
| `--input` | `#878E9A` | `#737E90` | Every control's edge: 3.14:1 on menus, 4.02:1 on the floor |
| `--header-line` (new) | transparent | `#374151` | The line under the header ([decision 3](#3-the-band-gets-its-own-class-ink-and-dark-means-dark-mode-only)) |

`--input` sits between two limits: lighter edges pass 3:1 more easily, but shadcn fills fields with `--input` at 30% in dark, so a lighter `--input` makes the placeholder fail. At `#737E90` the placeholder is 4.63:1 on a field on a card.

| Status | Dark: text on fill | Contrast | As an icon on a card / in a menu |
|---|---|---|---|
| Sending | `#AAB9FD` on `#1E2852` | 7.47 | 7.74 / 6.79 |
| Retrying, POS down | `#F8C56B` on `#3A2A12` | 8.68 | 9.22 / 8.09 |
| Synced | `#7FDCA6` on `#133524` | 8.12 | 8.87 / 7.78 |
| Stopped (Failed, Rejected, Setup required) | `#FCA29B` on `#3D1715`, border `#6B2A25` | 8.09 | 7.54 / 6.61 |
| Stuck | `#FFFFFF` on `#D92D20`, as in light | 4.83 | – |

The Needs attention card's tint carries text at 13.09:1 and hints at 7.20:1. `--chart-*` and `--sidebar-*` keep shadcn's dark values: the page uses neither.

### 3. The band gets its own class, `.ink`, and `.dark` means dark mode only

- **Claude's call: a new class `.ink`** holds today's `.dark` values, the header's ink. It also holds the light status colours and every other variable except `--header-line`, so the band borrows nothing else from the page.
  - `Header.tsx` and `LandingScreen.tsx` use `ink` instead of `dark`.
  - Colours come from the closest element that sets them, so the band looks the same whatever mode the page is in.
  - **Why:** with `.dark` shared, every dark mode colour would repaint the band. The worst case: the landing page's white chits draw their status words in the status colours, so a dark mode green such as `#7FDCA6` on white paper is 1.58:1, on the first page every visitor sees.
  - **Rejected:** raw colours such as `bg-[#111827]`, which break shadcn's rule and which the redesign removed. Sharing `.dark`, which is the problem.
- **shadcn's `dark:` styles apply inside both:** `@custom-variant dark (&:is(.dark *, .ink *));`. Both are dark surfaces, so a part in the header keeps the dark-surface styles it has today, such as the account pill's `dark:bg-input/30`. Only the colours differ, and they come from the closest set.
- **`.ink` sets `color-scheme: dark`,** so anything the browser draws inside it is dark too.
- **The owner's choice: the header stays the darkest band in both modes,** with a thin line under it in dark mode.
  - The line is `--header-line`: transparent in light, so the light header doesn't change, and `#374151` in dark. It's a variable, not a `dark:` override.
  - **The header draws the line as its own bottom edge, and `.ink` leaves `--header-line` out,** so the header takes it from the page, as CSS variables pass down from the element around them. If `.ink` set it, the line would look the same in both modes. This needs no extra element, and no colour override on shadcn's `Separator`.
  - **Rejected (the owner):** the header taking the page's colour in dark mode. The band the owner approved would only exist in light.
  - **Rejected (Claude):** a header lighter than the page. A lighter surface reads as raised, like a card, and competes with the order cards.
- **Menus that open from the header follow the page's mode.** They render outside the header, so they take the page's `--popover`. The redesign said these "stay light"; in dark mode they're dark.
- **The landing page is the band for everyone,** the same in both modes, with no mode button. Its chits keep dark green, blue and amber words on white paper, from `.ink`'s light status colours.

### 4. Parts with fixed colours

Claude's calls; none needed the owner.

- **GrabFood logo: unchanged,** and never recoloured. The PNG has a see-through background and green letters, which measure 5.17:1 on a dark card and 2.84:1 on white. Logos are exempt from contrast ([WCAG 1.4.3](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)).
- **Microsoft sign-in button: unchanged.** It's only on the landing page.
- **Toast:** follows the mode ([decision 1](#1-a-moon-button-in-the-header-picks-the-mode)).
- **Waking up, the errors, no access and the crash screen:** their icons and words already use theme colours, so they follow the mode with no change.
- **The browser's own parts** (scrollbars, built-in controls) follow the mode through `color-scheme` ([MDN](https://developer.mozilla.org/en-US/docs/Web/CSS/color-scheme)). `next-themes` sets it on `<html>`, and `.ink` sets it for the band.
- **A button that sets its own colours uses shadcn's `secondary` variant,** found in the Chrome walk. `outline` adds `dark:bg-input/30` and `dark:border-input`, which outrank the part's own colours in dark mode, so the cards lost their alarm fill and picked outline, and the merchant picker its picked look. `secondary` has no `dark:` colours, and its words are `--foreground` in every set.

### 5. Proof: a contrast check in the build, and a walk through in Chrome

The owner chose both.

**The contrast check** (its shape is Claude's call):

- A Node script with no new package, run by the npm `build` script before `vite build`, so `dotnet build` fails on it like ESLint and Prettier ([ADR-0028 §7](../../../adr/ops-portal/0028-ops-portal-react-page.md#7-eslint-reacts-hook-rules-and-prettier-fail-the-build)).
- It reads `:root`, `.dark` and `.ink` from `index.css`. The colours it checks are hex, as ours already are.
- **It fails when `.dark` or `.ink` leaves out a variable `:root` defines,** except `--radius`, the one that isn't a colour, and `--header-line` in `.ink`, which the band takes from the page. That catches a slip like `--selection` with no list to keep up. `.dark` and `.ink` come after `:root` in the file, so their values win.
- **It fails when a listed pair is under its minimum,** in each set the list names for it (the page's pairs in `:root` and `.dark`, the band's in `.ink`):
  - 4.5:1 for words, placeholders included ([WCAG 1.4.3](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html));
  - 3:1 for control edges, the focus ring, the selected outline and meaningful icons ([WCAG 1.4.11](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html));
  - never rounded: 4.499:1 fails.
- **It mixes a see-through colour with what's behind before measuring,** such as `dark:bg-input/30` on a card or on the floor.
- **The pairs list sits beside the script,** one line per pairing the page draws: words on each surface, statuses on their fills and as icons on cards and in menus, red and blue text, outlines, control edges, and the band's chits. Disabled controls are left out, because WCAG exempts inactive components.
- **What it can't prove:** a pairing nobody listed. The Chrome walk looks for those, and each one found joins the list.

**The Chrome walk** covers light and dark, and a first visit on a dark computer, which opens light. Screenshots of each go to the owner.

- The orders page, with Needs attention picked, a filter set, and the disabled Store filter.
- Every menu: merchant, Status with its icons, Reason and account.
- The order panel's Timeline, Order data and Technical details.
- As Admin: the re-run dialog and the toast.
- Waking up, both errors, no access, and the landing page.
- Keyboard focus on cards, filters and rows.
- A reload in dark shows no white flash.
- A click in one tab changes the other.

## Documents this changes

- **[PRD §7.2](../../../product/prd.md#72-ops-portal-page):** a new OPS-9, "Light and dark mode". A moon button in the header switches between light and dark with one click. The page starts light, and remembers the choice in that browser. Acceptance: given dark mode is on, when the page is reloaded, then it opens dark with no light flash.
- **[PRD §7.7](../../../product/prd.md#77-non-functional-requirements), NFR-8:** "The page meets WCAG 2.2 AA **in light and dark mode**: keyboard navigation, contrast and labels."
- **[Redesign spec](2026-12-17-portal-redesign-design.md):** the non-goal "no dark mode for the page" goes. Decision 3's header uses `.ink`, not `.dark`, and "Menus that open from the header … stay light" becomes "follow the page's mode".
- **[Screens spec](2026-12-15-orders-page-screens-design.md#header):** the header gains the mode button. The rule "A filled colour means status" holds in both modes.
- **[ADR-0028](../../../adr/ops-portal/0028-ops-portal-react-page.md):** §7 adds the contrast check to the build. §9 adds dark mode: shadcn's class approach, `next-themes` and why, `.ink` for the band, and the script that runs before the page draws.

## Left to the builder

- Final colour values, within the check and the Chrome walk.
- Where the script and its pairs list sit, and their format.
- The words in the check's failure message, as long as it names the pair, both colours, the ratio and the minimum.

## How it's checked

- `dotnet build PosOrderRelay.slnx` passes with "0 Error(s)", the contrast check included.
- **The check is seen failing once:** with `--selection` removed from `.dark`, the build fails and names it. Then it goes back.
- The Chrome walk in [decision 5](#5-proof-a-contrast-check-in-the-build-and-a-walk-through-in-chrome), with screenshots to the owner.
- `python .github/scripts/check_links.py .` passes.
