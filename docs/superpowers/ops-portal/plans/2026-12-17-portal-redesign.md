# Ops portal redesign: implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** the live portal looks like its design canvas: a grey floor with white panels, an ink header, status pills, Inter with readable IDs, a journey-order strip and a labelled filter toolbar.

**Architecture:** the look lives in shadcn/ui's CSS variables in `index.css`, plus new status variables used through `Badge` variants. Components change only their classes and layout, never their data or hooks. Each task is one commit, and the page builds and runs after each one.

**Tech stack:** React 19, TypeScript, Tailwind CSS v4, shadcn/ui (Radix base, Nova style), Vite, built by `dotnet build`.

**Spec:** [2026-12-17-portal-redesign-design.md](../specs/2026-12-17-portal-redesign-design.md). It's the authority for every value below.

## Global constraints

- Components never name a raw colour (`bg-red-600`, `#B42318`). They use a variable's utility. The one exception is `MicrosoftSignIn.tsx`, whose colours are Microsoft's brand rules.
- No `font-mono` anywhere. IDs use `type-id`; times and counts use `tabular-nums`.
- Words decided in the [screens spec](../specs/2026-12-15-orders-page-screens-design.md) don't change. New words come only from the design spec.
- React code style ([react-code-style.md](../../../../.claude/rules/react-code-style.md)): function declarations, no ternaries, `&&` only on one plain boolean, `Props` types, one component per file. `components/ui/` is shadcn's code and is exempt.
- The shadcn CLI is the pinned `npx shadcn`, never `@latest` ([ADR-0028 §9](../../../adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui)).
- No React tests exist ([Q10](../../../open-questions.md#to-decide)). Each task's check is `dotnet build PosOrderRelay.slnx` ending in exactly "0 Error(s)" (ESLint, Prettier and `tsc` run inside it), plus the greps the task names.
- Every commit uses Conventional Commits and ends with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Stage by explicit path.

## Review focus

The page has no automated UI tests, so these get checked by eye in Task 8. Most likely first:

1. **A 1366px-wide laptop:** the toolbar wraps without cutting off a disabled filter's sentence, the strip keeps "Counted at … Refresh" together, and the first table row is visible without scrolling.
2. **Menus from the dark header (the account menu) render light and readable**, because shadcn renders them outside the header.
3. **Keyboard focus is visible on the ink header:** the ring there uses the dark ring colour, `#748FFC`, 5.98:1 on ink.
4. **Long text:** a long store name, a long reason and a long search in the table title wrap instead of overflowing.
5. **The loading, empty, error and waking-up states** still render, inside panels, with the new colours.

---

### Task 1: The colours

**Files:**
- Modify: `ops-portal/src/web/src/index.css`: the `:root` and `.dark` values, plus the new variables registered in `@theme inline`.
- Modify: `ops-portal/src/web/src/components/ui/badge.tsx`: add 5 variants.
- Modify: `ops-portal/src/web/src/lib/statuses.ts`, `components/OrderCard.tsx`, `components/OrderCards.tsx`, `components/OrderPanel.tsx`, `components/OrderPanelBody.tsx`, `components/OrderTimeline.tsx`, `components/OrdersTable.tsx`.
- Docs: `docs/adr/ops-portal/0028-ops-portal-react-page.md` §9; `docs/superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md` (its colour rule).

**Interfaces:**
- **Produces CSS variables, each registered as `--color-<name>`, so Tailwind makes `bg-`, `text-`, `border-`, `fill-` and `stroke-` utilities:** `status-sending`, `status-sending-foreground`, `status-retrying`, `status-retrying-foreground`, `status-in-pos`, `status-in-pos-foreground`, `status-stopped`, `status-stopped-foreground`, `status-stopped-border`, `status-stuck`, `status-stuck-foreground`, `selection`.
- **Produces** `type Tone = "sending" | "retrying" | "inPos" | "stopped" | "stuck"` in `lib/statuses.ts`. `statusWord` returns `"stuck"` for a stuck order and `"stopped"` for Failed, Rejected, Waiting for setup and unknown statuses.
- **Produces `Badge` variants** `sending`, `retrying`, `inPos`, `stopped` and `stuck`, each `bg-status-<x> text-status-<x>-foreground` (`inPos` uses `status-in-pos`).
- **Produces** `toneDot: Record<Tone, string>`, which is the `bg-…-foreground` of each status (`stuck` → `bg-status-stuck`), and `toneText: Record<Tone, string>`, which is `text-status-<x>-foreground` (`stuck` → `text-status-stopped-foreground`).

- [ ] **Step 1: Set the light variables in `:root`**, as hex, with values copied from the spec's two colour tables:
  - `--background #F6F7F9`; `--foreground`, `--card-foreground` and `--popover-foreground` `#111827`; `--card` and `--popover` `#FFFFFF`.
  - `--primary` and `--ring` `#3B5BDB`; `--primary-foreground #FFFFFF`.
  - `--secondary`, `--muted` and `--accent` `#F3F4F6`, with `#111827` foregrounds.
  - `--muted-foreground #4B5563`; `--destructive #B42318`; `--border #EEF0F3`; `--input #878E9A`; `--selection #F7F9FF`.
  - The status pairs from the spec, and `--status-stopped-border #F7D4D0`.
  - Leave `--chart-*`, `--sidebar-*` and `--radius` as they are.
- [ ] **Step 2: Set `.dark` to the ink palette:**
  - `--background #111827`; `--foreground`, `--card-foreground` and `--popover-foreground` `#FFFFFF`.
  - `--card`, `--popover`, `--secondary`, `--muted` and `--accent` `#1F2937`.
  - `--muted-foreground #C9CED6`; `--border #374151`; `--input #6B7280` (3.67:1 on ink); `--ring #748FFC` (5.98:1 on ink).
  - `--primary #FFFFFF`; `--primary-foreground #111827`.
  - The status variables keep their light values, so pills look the same everywhere.
- [ ] **Step 3: Add the five `Badge` variants** to `badgeVariants` in `components/ui/badge.tsx`.
- [ ] **Step 4: Rename `Tone` and rewrite `toneDot` and `toneText`** in `lib/statuses.ts` as the Interfaces say. Update `OrderCards.tsx`: Needs attention gets `tone="stopped"`.
- [ ] **Step 5: Replace raw colours with the variables:**
  - `OrderCard.tsx:68`: `text-red-700` becomes `text-status-stopped-foreground`.
  - `OrderPanelBody.tsx:121` and `OrderTimeline.tsx:135`: `text-amber-700` and `border-amber-500` become `text-status-retrying-foreground` and `border-status-retrying-foreground`.
  - `OrderPanel.tsx:110`: `<Badge variant={word.tone}>` instead of `outline` plus `toneText`.
  - `OrdersTable.tsx:74-81`: the status cell becomes `<Badge variant={word.tone}>{word.word}</Badge>`, without the dot.
- [ ] **Step 6: Edit ADR-0028 §9 in place:**
  - The bullet "The design canvas was a prototype… The look is shadcn/ui's." becomes: the canvas sets the look too, and its colours are mapped onto shadcn's variables in `index.css`, with named status colours used through `Badge` variants. Link the design spec.
  - Add "Revised 2026-12-17: the look follows the canvas (§9)" to the date line, joined to the existing 2026-12-17 revision.
- [ ] **Step 7: Edit the screens spec's rule** "Colour means status, nowhere else…" to the spec's exact wording: "A filled colour means status: blue Sending, amber Retrying, green In POS, red Needs attention. A blue outline means selected or focused."
- [ ] **Step 8: Verify.**
  - Run `grep -rnE "(bg|text|border|fill|stroke)-(red|amber|green|blue|slate|gray)-[0-9]" ops-portal/src/web/src/components ops-portal/src/web/src/screens | grep -v components/ui/`. Expected: hits only in `OrderRoute.tsx`, `RouteStops.tsx`, `RouteChit.tsx`, `LandingHeader.tsx` and `MicrosoftSignIn.tsx` (Task 3 owns the first four).
  - Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)".
  - Run `PYTHONIOENCODING=utf-8 python .github/scripts/check_links.py .`. Expected: "all links and anchors resolve".
- [ ] **Step 9: Commit:** `feat(ops-portal): give the page the canvas's colours and status pills`.

### Task 2: Inter, with readable IDs

**Files:**
- Create: `ops-portal/src/web/src/assets/fonts/InterVariable.woff2`; `ops-portal/src/web/src/assets/fonts/OFL.txt`.
- Modify: `index.css` (`@font-face`, `--font-sans`, the `type-id` utility; remove the Geist import); `package.json` and `package-lock.json` (remove `@fontsource-variable/geist`).
- Modify: `OrdersTable.tsx:93`, `OrderPanel.tsx:138`, `OrderPanelBody.tsx` (the POS order no.), `RerunDialog.tsx:138`, `OrdersError.tsx:27`, `SearchBox.tsx` (the `Input`).
- Docs: ADR-0028 §9.

**Interfaces:**
- **Produces** the Tailwind utility `type-id`: `@utility type-id { font-feature-settings: "ss02", "tnum"; }`.
- **Produces** `--font-sans: "Inter", sans-serif`.

- [ ] **Step 1: Download the font file.** Download `https://rsms.me/inter/font-files/InterVariable.woff2` into `assets/fonts/`. Run `sha256sum` on it. Expected: `693b77d4f32ee9b8bfc995589b5fad5e99adf2832738661f5402f9978429a8e3`. Stop if it differs.
- [ ] **Step 2: Download the licence.** Download Inter v4.1's licence, `https://raw.githubusercontent.com/rsms/inter/v4.1/LICENSE.txt`, as `OFL.txt`. Expected: it names the SIL Open Font License 1.1.
- [ ] **Step 3: Load Inter in `index.css`.**
  - Add `@font-face { font-family: "Inter"; src: url("./assets/fonts/InterVariable.woff2") format("woff2"); font-weight: 100 900; font-style: normal; font-display: swap; }`.
  - Set `--font-sans: "Inter", sans-serif`.
  - Add the `type-id` utility.
  - Remove `@import "@fontsource-variable/geist"`. Then run `npm uninstall @fontsource-variable/geist` in `ops-portal/src/web`.
- [ ] **Step 4: Put IDs in `type-id`.** In each file listed, replace `font-mono text-xs` with `type-id`, at the neighbours' size. Add `type-id` to the search `Input` and to the POS order no. value in `OrderPanelBody.tsx`.
- [ ] **Step 5: Edit ADR-0028 §9.**
  - In the Nova bullet, "Lucide icons and the Geist font" becomes Lucide icons.
  - Add a bullet: the font is Inter's official `InterVariable.woff2` v4.1, committed in `src/assets/fonts/` with its OFL-1.1 licence, SHA-256 `693b77d4…8429a8e3`.
  - The npm packages drop `ss02` and `zero`, which IDs need ([rsms.me/inter](https://rsms.me/inter/)). IDs use `type-id`.
- [ ] **Step 6: Verify.**
  - Run `grep -rn "font-mono\|fontsource" ops-portal/src/web/src ops-portal/src/web/package.json`. Expected: no hits.
  - Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)".
  - Run the link check. Expected: it resolves.
- [ ] **Step 7: Commit:** `feat(ops-portal): set the page in Inter with distinct letters in IDs`.

### Task 3: The ink frame

**Files:**
- Modify: `components/Header.tsx`, `components/LandingHeader.tsx`, `screens/LandingScreen.tsx`, `components/OrderRoute.tsx`, `components/RouteStops.tsx`, `components/RouteChit.tsx`.

**Interfaces:** consumes Task 1's `.dark` palette and status utilities.

- [ ] **Step 1: Make the header ink.** `Header.tsx`'s `<header>` gets `dark bg-background text-foreground` and loses `border-b`. The `Waypoints` mark sits in a `size-7 rounded-lg bg-foreground text-background` tile. Inside the dark scope, that's white with ink, and no raw colour. The role `Badge` stays `secondary`. The account menu needs no change: it renders outside the header.
- [ ] **Step 2: Move the landing screen to the variables.** The root `div` becomes `dark bg-background text-foreground`. Then:
  - `text-slate-100`, `text-slate-300` and `text-slate-400` become `text-foreground` and `text-muted-foreground`.
  - `border-white/10` becomes `border-border`.
  - `LandingHeader`'s `text-slate-400` becomes `text-muted-foreground`.
- [ ] **Step 3: Move the route's colours to the variables:**
  - The status words' fills: `blue-600` → `fill-status-sending-foreground`, `amber-700` → `fill-status-retrying-foreground`, `green-700` → `fill-status-in-pos-foreground`, `slate-600` (Received) → `fill-muted-foreground`.
  - The amber rings: `stroke-amber-400` → `stroke-status-retrying-foreground`.
  - The busy pill text: `fill-amber-400` → `fill-status-retrying`.
  - The arrival check: `fill-green-500` → `fill-status-in-pos-foreground`.
  - Neutral strokes and fills: `slate-600` → `border`, `slate-800` → `card`, `slate-400` → `input`, `slate-300` and `slate-200` → `muted-foreground` and `foreground`. The relay pulse's `stroke-blue-400` → `stroke-ring`.
  - Chits keep their white paper. A chit's rule line uses `stroke-border`.
- [ ] **Step 4: Verify.**
  - Run Task 1's grep. Expected: only `MicrosoftSignIn.tsx`.
  - Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)".
- [ ] **Step 5: Commit:** `feat(ops-portal): frame the page in the landing band's ink`.

### Task 4: Cards, title and merchant scope

**Files:**
- Modify: `components/OrderCard.tsx`, `components/OrderCards.tsx`, `components/PageTitle.tsx`, `components/MerchantPicker.tsx`, `components/StoreChips.tsx`, `screens/OrdersScreen.tsx`.
- Docs: the screens spec ("Title and merchant", "Cards").

**Interfaces:**
- **Produces** `OrderCard`'s new boolean prop `alarm`: true only for Needs attention with a count above 0. `OrderCards` passes `alarm={counts !== undefined && counts.needsAttention > 0}`.

- [ ] **Step 1: Restyle the card.** `OrderCard` becomes a white panel: `bg-card`, a 1px `border`, `rounded-xl`, `p-4`, `text-left`. It keeps the `Button` with `aria-pressed`.
  - **Selected:** `border-2 border-primary bg-selection`, with no `ring`.
  - **`alarm`:** `bg-status-stopped border-status-stopped-border`, and the count in `text-status-stopped-foreground`.
  - **The stuck note** becomes `<Badge variant="stuck">`.
  - **The dot** shows for every tone. All orders passes no tone, as today.
- [ ] **Step 2: Rebuild the title row.** `PageTitle` puts "Orders" (`text-2xl font-semibold`) and the period (`text-lg text-muted-foreground`) on one baseline (`flex items-baseline gap-3`). Under them goes the line "Pick a card or a store to list those orders below." (`text-sm text-muted-foreground`).
- [ ] **Step 3: Restyle the merchant picker.** Its trigger shows `<span class="text-muted-foreground">Merchant</span> · <span class="font-semibold">{selectedLabel}</span>` and sizes to its content (drop `w-80`; keep the popover `w-80`). In `OrdersScreen`, it moves above `PageTitle`, aligned left.
- [ ] **Step 4: Relabel the store chips.** The label becomes "Stores with the most orders needing attention", with no colon. The chip count is `<Badge variant="stopped">`.
- [ ] **Step 5: Add the new words to the screens spec.** Under "Title and merchant": the hint line and the `Merchant · …` label. Under "Cards": the chips' label.
- [ ] **Step 6: Verify.** Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)". Run the link check. Expected: it resolves.
- [ ] **Step 7: Commit:** `feat(ops-portal): make Needs attention the loudest card and put the merchant scope first`.

### Task 5: The strip in journey order

**Files:**
- Modify: `components/StatusStrip.tsx`, `screens/OrdersScreen.tsx`.
- Docs: `docs/open-questions.md` (Q26); the screens spec ("Status strip").

- [ ] **Step 1: Make the strip a panel inside `<main>`.** In `OrdersScreen`, the `StatusStrip` moves into `<main>` as its first child. Its section becomes `bg-card rounded-xl border px-4 py-3`, with no `border-b`.
- [ ] **Step 2: Rebuild the strip's row.** Its order: `LastOrder` received, `ArrowRight` (`aria-hidden`, `text-muted-foreground`), `LastOrder` processed, `ArrowRight`, then the POS pill. The pill is `<Badge variant="inPos">` when no store's POS is down, otherwise `variant="retrying"`, with the existing `posHealth` words. Then one `div` holding "Counted at …" and the Refresh button, `ml-auto flex items-center gap-3`. That's the only `ml-auto` in the row.
- [ ] **Step 3: Add Q26 to open-questions.md**, under "To decide": **When does a "last order" time look late?**
  - The strip shows "1 h ago" plainly, and the canvas drew late times in amber, but no rule says when.
  - The answer is probably tied to the demo's traffic. Owner: Product owner. Before: M5 (non-blocking). Affects: the screens spec's Status strip section.
- [ ] **Step 4: Update the screens spec's "Status strip".** The facts read in journey order with arrows, "Counted at" and Refresh sit together, POS health is a pill, and lateness is Q26.
- [ ] **Step 5: Verify.** Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)". Run the link check. Expected: it resolves.
- [ ] **Step 6: Commit:** `feat(ops-portal): read the status strip in the order an order travels`.

### Task 6: The filter toolbar

**Files:**
- Modify: `components/ui/select.tsx` (`SelectTrigger`), `components/ChoiceSelect.tsx`, `components/PeriodPicker.tsx`, `components/SearchBox.tsx`, `components/FiltersBar.tsx`.
- Docs: the screens spec ("Filters and search").

**Interfaces:**
- **Produces:** `SelectTrigger` styles `data-set="true"` as `border-2 border-primary bg-selection`, and `disabled` as `bg-muted text-muted-foreground` (keep shadcn's own disabled opacity off for it, so the sentence stays readable).

- [ ] **Step 1: Add the set and disabled looks** to `SelectTrigger`'s classes in `components/ui/select.tsx`, as the Interfaces say.
- [ ] **Step 2: Rebuild `ChoiceSelect`'s trigger.**
  - It shows `<span class="text-muted-foreground">{label}</span> · <span class="font-semibold"><SelectValue placeholder={disabledText} /></span>`.
  - It sizes to its content: `w-auto`, dropping `w-52`.
  - It passes `data-set={value !== undefined}`, and drops the `title` attribute.
- [ ] **Step 3: Rebuild `PeriodPicker`'s trigger** in the same pattern: `Period · {value}`, `w-auto`, and `data-set` when the period isn't `today` or a date is picked.
- [ ] **Step 4: Move search into the toolbar.** `SearchBox`'s form becomes `flex w-full max-w-96 gap-2`. In `FiltersBar`, the outer `section` becomes one `flex flex-wrap items-center gap-2` row: `SearchBox`, the five filters, then Clear filters.
- [ ] **Step 5: Update the screens spec's "Filters and search".** Each filter shows its name and value. A filter that isn't "All …" (or Today) has the selection look, and search leads the row.
- [ ] **Step 6: Verify.** Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)". Run the link check. Expected: it resolves.
- [ ] **Step 7: Commit:** `feat(ops-portal): name every filter and keep search with them`.

### Task 7: The table panel

**Files:**
- Modify: `components/OrdersTable.tsx`, `components/OrdersPager.tsx`, `components/OrdersEmpty.tsx`, `components/OrdersError.tsx`, `screens/OrdersScreen.tsx`.
- Docs: the screens spec ("Table").

**Interfaces:**
- **Produces** new `OrdersTableProps` fields: `totalCount: number | undefined` (`undefined` while loading), `search: string | undefined`, and `pager: ReactNode`.

- [ ] **Step 1: Wrap the table in a panel with a heading.**
  - `OrdersTable` renders a `section` with `bg-card rounded-xl border overflow-hidden`.
  - Its header row holds the title `h2` (`text-lg font-semibold`) and, beside it, "Newest first. Select an order to view its details." (`text-sm text-muted-foreground`). Remove the `TableCaption`, and label the table with `aria-labelledby` pointing at the `h2`.
  - Then come the table and `{pager}`.
- [ ] **Step 2: Write the title from `totalCount` and `search`.** The text is "1 order" for 1, otherwise "{n} orders", with the number formatted `en-MY`. With a search, it adds ` matching "{search}"`. While `totalCount` is `undefined`, a `Skeleton` takes the number's place.
- [ ] **Step 3: Style the table rows.**
  - Header cells: `bg-muted/50 text-muted-foreground`.
  - The open row (`data-state="selected"`): `bg-selection`, with a 3px `primary` bar on its first cell (`shadow-[inset_3px_0_0_var(--primary)]`).
- [ ] **Step 4: Move the pager inside the panel.** `OrdersPager` gets `border-t px-4 py-3`. `OrdersScreen` passes `totalCount`, `search={filters.orderId}` and `pager={<OrdersPager …/>}` to `OrdersTable`, and no longer renders the pager beside it.
- [ ] **Step 5: Put the empty and error states in panels.** `OrdersEmpty` and `OrdersError` become `bg-card rounded-xl border p-8`. Drop the dashed border, and keep their words.
- [ ] **Step 6: Update the screens spec's "Table".** Add the title with its count, the panel, and the pager inside it.
- [ ] **Step 7: Verify.** Run `dotnet build PosOrderRelay.slnx`. Expected: "0 Error(s)". Run the link check. Expected: it resolves.
- [ ] **Step 8: Commit:** `feat(ops-portal): give the order list a titled panel`.

### Task 8: Prove it runs

There's no commit unless a fix is needed. A fix is its own commit, named for what it fixes.

- [ ] **Step 1: Start the app.** Start the AppHost the usual way (`aspire run` from the repo root, or the AppHost's `dotnet run`). Start the `demo-data` resource from the dashboard. Open the portal.
- [ ] **Step 2: Screenshot at 1440×900 and 1366×768,** and compare each with the canvas and the spec:
  - the orders page
  - Needs attention picked
  - Store disabled with All merchants
  - one merchant with Store set
  - the order panel open
  - a search with no match
  - the landing page (sign out, or the canvas's signed-out state)
- [ ] **Step 3: Walk the Review focus list.**
  - Tab through the header, cards, filters and rows: focus is visible everywhere.
  - Open the account menu: it's light and readable.
- [ ] **Step 4: Run the final build.** Run `dotnet build PosOrderRelay.slnx` once more on the last commit. Expected: "0 Error(s)".
