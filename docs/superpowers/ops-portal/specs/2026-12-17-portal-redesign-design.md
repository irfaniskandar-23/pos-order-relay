# Ops portal redesign: the look the canvas drew

The live portal follows the [screens spec](2026-12-15-orders-page-screens-design.md)'s layout and words, but not the [design canvas](https://claude.ai/artifact/QjRKyXGFefBh6o6kYcBq3k)'s look. This spec decides the look, so the page has clear levels and a new support agent can read it without help ([PRD §3](../../../product/prd.md#3-users-and-personas), and [US-12](../../../product/prd.md#6-user-stories)'s 2-minute goal).

## Why

- The owner's review of the live page: it "feels like a blank piece of white paper", with no hierarchy and no header contrast. The table mixes fonts, and the status strip is hard for a newcomer to read.
- **The cause:** [ADR-0028 §9](../../../adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui) made the canvas "layout and words only", and shadcn/ui's plainest theme (`neutral`) filled in the look. Every colour has zero chroma, and `--background` and `--card` are both pure white.

## Goals, non-goals, anti-goals

- **Goals:** in 2 seconds the eye finds ① the app frame, ② whether the system is OK, ③ what needs attention, ④ the list. Every control says what it is. The page meets WCAG 2.1 AA.
- **Non-goals:** no new screens, no new data, no API change. Dark mode is decided in its [own spec](2026-12-18-dark-mode-design.md).
- **Anti-goals:** changing a decided word or the decided layout; colour that means anything but status, selection or focus; a dashboard that looks like a SaaS template (stat tiles, gradients, a sidebar).

## Constraints

- Parts stay shadcn/ui's, on the Radix base and the Nova style. Components never name a raw colour: they use the theme's variables (the [shadcn skill](../../../../ops-portal/src/web/.claude/skills/shadcn/SKILL.md)'s rules).
- Fonts are bundled into the page, never loaded from another site ([ADR-0028 §9](../../../adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui)).
- The page doesn't poll. Refresh is the only reload ([ops-portal/CLAUDE.md](../../../../ops-portal/CLAUDE.md#rules-1), React rule 4).
- Demo scale: nothing that needs a build step or a service ([ADR-0008](../../../adr/general/0008-zero-cost-hosting.md)).

## Decisions

Each was chosen by the owner, one at a time, on 2026-12-17.

### 1. Tools: shadcn/ui's skill, and no MCP server

Done in commit `08203c5`, and recorded in [ADR-0028 §9](../../../adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui).

### 2. Colours: the canvas's, mapped onto shadcn's variables

- **Chosen:** set shadcn's variables in [`index.css`](../../../../ops-portal/src/web/src/index.css) to the canvas's colours, and add named status colours for what shadcn has no slot for. This is the skill's own route for applying a design to shadcn.
- **Rejected:** a stock shadcn theme such as "blue", because those keep the page and the cards both white, so the blank paper stays. A different style (Maia, Lyra), because a style changes shapes, not colours.

| Variable | Value | Used for |
|---|---|---|
| `--background` | `#F6F7F9` | The page floor |
| `--card`, `--popover` | `#FFFFFF` | Panels: strip, cards, table, menus |
| `--foreground` | `#111827` | Text |
| `--muted-foreground` | `#4B5563` | Hints and labels: 7.05:1 on the floor, 7.56:1 on white. One value everywhere; the canvas's `#6B7280` is 4.51:1 on the floor, too close to the limit, and a per-place rule would be easy to break |
| `--primary`, `--ring` | `#3B5BDB` | Selection and focus outlines, main buttons (5.67:1 both ways) |
| `--selection` (new) | `#F7F9FF` | The fill of a selected card, a set filter, the open table row and the picked menu item |
| `--secondary`, `--muted`, `--accent` | `#F3F4F6` | Hover, disabled fills, ghost buttons |
| `--destructive` | `#B42318` | The stopped red, so the page has one red |
| `--border` | `#EEF0F3` | Panel edges, which only group content |
| `--input` | `#878E9A` | Edges of every control: what you type into, pick from or press. 3.08:1 on the floor, 3.3:1 on white, 3.13:1 on the selection fill (WCAG 1.4.11 asks 3:1) |

`--chart-*` and `--sidebar-*` stay as they are: the page uses neither.

shadcn's `outline` Button drew its edge in `--border` on the light page (it already takes `--input` in dark), which almost vanishes on the floor (1.07:1). Its variant takes `--input` instead, so Refresh, Search, the store chips, the pager and the merchant button show their edges. The cards are outline Buttons that read as panels, so they keep `--border`.

**Status colours** are new variables, registered in `@theme inline` and used through new `Badge` variants. Every one passes 4.5:1:

| Status | Text on fill | Contrast | Where |
|---|---|---|---|
| Sending | `#2F4AB8` on `#EEF2FF` | 6.73 | pills, card dot |
| Retrying, POS down | `#93510A` on `#FFF6E5` | 5.72 | pills, card dot, strip pill |
| Synced | `#1B7342` on `#ECF7F0` | 5.35 | pills, card dot |
| Stopped (Failed, Rejected, Setup required) | `#B42318` on `#FEF3F2` | 6.05 | pills, Needs attention card tint (border `#F7D4D0`) |
| Stuck | `#FFFFFF` on `#D92D20` | 4.83 | solid pill, "3 stuck" note |

### 3. Hierarchy: a dark frame, a light content area

- **Chosen:** the header is ink `#111827`, the landing band's ink. It uses `className="ink"`, so every part in it takes the band's variables, the same in light and dark mode ([dark mode spec, decision 3](2026-12-18-dark-mode-design.md#3-the-band-gets-its-own-class-ink-and-dark-means-dark-mode-only)). The `.ink` block holds the ink palette: background `#111827`, text `#FFFFFF`, secondary text `#C9CED6` (11.22:1), borders `#374151`. The landing band uses the same variables instead of its raw `bg-[#111827]`. The brand mark sits on a white tile. The account button is decision 7. Menus that open from the header (the account menu) render outside it and follow the page's mode. On the landing page, the route's status words use the status colours, and the rest of its colours use the band's variables.
- **The same for both options:**
  - The strip leaves the header and becomes a white panel on the floor.
  - **Needs attention is the loudest card when it has orders:** stopped tint, red "3 stuck" pill, and its count in the stopped colour. At 0 it looks like the other cards.
  - **A selected card gets a 2px `--primary` border and the `--selection` fill**, never louder than an alarm.
  - Every card except All orders keeps its status dot. Needs attention keeps its red dot at 0 and loses only the tint. The stuck note shows only when some are stuck.
  - **Three type levels:** page title, section title (the table's), then labels and hints.
- **Rejected:** a white header as the canvas drew it (too little contrast, the owner's complaint); a sidebar shell (one page, so nothing to navigate, and it takes the table's width).

### 4. Status strip: in journey order

```
Last order received 10:42 AM · 1 h ago  →  Last order processed 10:42 AM · 1 h ago  →  No POS down right now      Counted at 12:41 PM [⟳ Refresh]
```

- **Chosen:**
  - The three facts sit in the order an order travels, joined by quiet arrows (Lucide `ArrowRight`, `aria-hidden`). The strip keeps its "System status" label for screen readers.
  - **POS health takes colour only when a POS is down:** plain grey "No POS down right now", or the amber pill "POS down at 1 store right now". It's about right now, and a green "POS online at every store" beside Failed and Stuck orders read as "all is well", which the table contradicted.
  - "Counted at" and Refresh are **one item** on the right, so they stay together when the row wraps. This also fixes the bug where two `ml-auto` split the free space.
  - The decided words stay.
- **Rejected:** ⓘ tooltips (hide essential meaning behind a hover); three stat tiles (a second row of cards above the order cards).
- **Not decided here:** when "1 h ago" should look late. It becomes [Q26](../../../open-questions.md#to-decide), and the strip shows the plain "ago" until then.

### 5. Type: Inter, one look in every column

- **Chosen:** Inter replaces Geist, from **Inter's official file**, `InterVariable.woff2` v4.1 from [rsms.me/inter](https://rsms.me/inter/).
  - It's 352,240 bytes, SHA-256 `693b77d4f32ee9b8bfc995589b5fad5e99adf2832738661f5402f9978429a8e3`, licensed OFL-1.1.
  - It's committed in `src/web/src/assets/fonts/` with its licence, and loaded by one `@font-face` rule with `font-display: swap`. `@fontsource-variable/geist` is removed.
- **Why the official file:** it's checked by its hash and licence, bundled into the page, and needs no npm font package.
- **Rules:**
  - **Every column reads as one font.** IDs, times and counts use Tailwind's `tabular-nums` (even-width digits, so a column of numbers lines up) and no other font feature. That covers the table, the order panel's header and timeline, the re-run dialog, the error reference and the search box, which takes IDs.
  - IDs are the same size as their neighbours. The order no. is semi-bold because it's what you click. No `font-mono` anywhere.
- **Rejected:**
  - Geist alone (ambiguous 0/O and 1/l/I); Geist with Geist Mono for IDs (two typefaces in one row).
  - Inter's `ss02` letter shapes for IDs (slashed 0, I and 1 with feet): next to plain text they read as a second font, which is the inconsistency this section fixes. Inter's normal 0 is narrower than its O, and a pasted ID still finds its order.

### 6. Filters, scope and the table's title

- **Chosen:** a toolbar row: search first, then `Period · Today`, `Platform · All platforms`, `Store · All stores`, `Status · All statuses`, `Reason · All reasons`, then **Clear filters**.
  - Each filter shows its name in grey and its value in bold.
  - Filters size to their text (no fixed width), so a disabled one shows the spec's whole sentence as its value: `Store · Pick a merchant at the top first`. "At the top" stays true: the merchant scope still sits above everything.
  - The name and value style is for the filter's button only. Its list keeps shadcn's look, with the picked item on the `--selection` fill. The Status list adds each status's icon in its colour ([decision 9](#9-the-order-panel-the-status-first-then-the-journey)'s statuses), since each kind now has its own icon to tell it apart.
  - **Every list drops below its button**, with a small gap, as the merchant picker's does. shadcn's `Select` defaults to placing the list over its button, with the picked item where the value was ([Radix: positioning mode](https://www.radix-ui.com/primitives/docs/components/select#change-the-positioning-mode)). That hid the filter's name and left nothing between the button and its choices, so every list on the page, the order panel's version picker included, sets `position="popper"`.
  - **A filter set to anything but its "All …" value gets the selection look** (2px `--primary` border, `--selection` fill), as the canvas's `.pick.set` did, so you can see what's narrowing the list. A disabled filter gets the `--muted` fill and grey text.
- **Rejected:** labels above each filter (three lines, which pushes the table toward the bottom of a 1366×768 laptop); hiding a filter until usable (against the decided "always visible").
- **Canvas fixes** (the builder's calls, confirmed with the owner):
  - **Merchant scope:** `Merchant · All merchants`, beside the title (decision 8). The merchant picker keeps its list and behaviour; only its label and place change.
  - **Under the title:** "Pick a card or a store to list those orders below."
  - **Table title** with the API's `totalCount` for the current filters: "23 orders", "1 order", and "4 orders matching 'GF-720'" only when a search is on. The "Newest first…" line sits beside it, and the pager moves inside the table's panel. While loading, the number is a grey bar. The empty and error states take the table panel's place, inside a panel of their own. The Admin's "Re-run all" bar sits between the filters and the table.
  - **Store chips label:** "Stores with the most orders needing attention".

### 7. The account button: a menu that looks like one

The canvas drew the account as a borderless name with a tiny role badge. On ink, that hides three things: that it's a button, that Sign out is behind it, and the role itself (the badge is `#1F2937` on `#111827`, 1.21:1).

- **Chosen:** an outlined pill, like the page's other menus. It holds the initials, the e-mail, the role as an outline chip ("Admin" or "Reviewer", white text, a `--input` border at 3.67:1) and a chevron. It uses shadcn's `outline` Button, which takes the band's variables in the header.
  - **The menu** shows the full e-mail, the role's name under it, and **Sign out** with its icon.
  - **The menu doesn't explain roles.** A limit is explained where someone meets it, as the order data's "Customer details are hidden for your role" note already does.
- **Rejected:** a separate Sign out button beside the account (one more control, and it repeats the menu); everything inline with no menu (too crowded for the header on a 1366px laptop).

### 8. The title row: the merchant beside "Orders", the date on the right

Stacked above the title, the merchant button had the least weight at the top of the page: a filter-sized outline under a 24px heading. People skipped it and met **Store · Pick a merchant at the top first** further down. The picker, "Orders", the date and the hint filled the left edge in four lines, and the rest of that width stayed empty.

- **Chosen:** one row. On the left, "Orders" and the merchant button; on the right edge, the period's name. The hint sits under the row.
  - The merchant button is shadcn's `lg` Button with 16px text, larger than a filter's, so it isn't read as one. A picked merchant keeps the selected look.
  - Its edge is a control's `--input` edge, like every outline button's (decision 2).
  - On a narrow screen the period's name wraps under "Orders".
  - "At the top" stays true for the Store filter's hint: the merchant still sits above everything it scopes.
- **Rejected:** the merchant button as the page's heading (a heading you click is unfamiliar, "Orders" stops being the title, and a long merchant name wraps at 24px); the merchant in the dark header (the status strip under it covers every merchant, so it would look merchant-only).

### 9. The order panel: the status first, then the journey

A support agent opens an order to learn what state it's in, why, what to do, and what happened. The panel answered those last. A status pill sat in the title, then a "What to do" banner and eleven detail rows in no groups. The timeline came after them, each step a sentence such as "Try 1: the POS answered 503". The words were informal ("In POS", "Waiting for setup", "Not in the POS yet"), and the timeline had no seconds, so nobody could see how long an attempt took. The panel snapped open: shadcn's Sheet moves 40 px in 0.2 s, and its `sm:max-w-sm` beat our 520 px, so it opened 384 px wide.

- **Chosen:** the [screens spec's order panel](2026-12-15-orders-page-screens-design.md#order-panel), drawn on the [panel canvas](https://claude.ai/artifact/WDDz5UQ3WrSU7gs8DVjPja) for nine cases.
  - **One word, icon, colour and meaning per status** ([screens spec, Statuses](2026-12-15-orders-page-screens-design.md#statuses)). "In POS" becomes Synced. "Waiting for setup" becomes Setup required, with a gear. "Try" becomes "attempt" in every label. An attempt is numbered only when its version has more than one: an order synced at once says "Synced to the POS", because the number only matters in a retry.
  - **Reason and source come from the database:** the catalog's title for `Orders.ReasonCode`, and the latest result's `PosCall`. Failed and Rejected can come from the POS or from the relay itself, so the panel never guesses which.
  - **Stored times only.** A duration is the time between two stored times, never a count from now.
  - **The journey reads oldest first**, because it's a story: received, the attempts, then the outcome. Earlier versions fold into one row each, so the latest version's attempts sit right under the update that caused them.
  - **The header shows the platform's own logo beside the order no., the owner's call.** A "GrabFood" badge and a generic delivery icon were offered, since the landing page draws the delivery app without the platform's logo; the owner chose the logo. The platform order ID sits under it as a labelled field, not a grey subtitle, so the order's name and its reference ID don't read as one line.
  - **Received has a green tick, the owner's call:** receiving the order is a step that succeeded, even when a later attempt fails. A neutral icon was offered, so that a green tick would only mean "synced"; the owner chose the tick.
  - **Technical details is a switch, not a role.** An engineer and a support agent can look at the same panel. Roles decide what's masked, not what's explained (decision 7).
  - **The Sheet slides the whole way in:** 0.3 s, easing out, to open; 0.2 s, easing in, to close; only a fade under "reduce motion". The motion is set in `ui/sheet.tsx`, the page's only sheet. The 520 px width is layout, so the panel sets it.
- **Rejected:**
  - A modal: it hides the list, and support works down the list one order at a time.
  - A wider panel: the content fits 520 px, and more width covers more of the list behind it.
  - Newest first: it puts the outcome above its cause, and with three versions, the latest version's attempts would sit above the update that caused them.
  - Keeping the status pill in the title: it repeats the summary.

## Page order

```
┏ header (ink): mark · Order Relay · Ops ··········· Malaysia time (UTC+8) · version · ((NA) e-mail [Admin] ⌄) ┓
  floor #F6F7F9
  ┌ strip panel: received → processed → ● POS ········· Counted at … [⟳ Refresh] ┐
  Orders  (Merchant · All merchants ⌄) ···················· Today, Thursday 17 December 2026
  Pick a card or a store to list those orders below.
  [All orders] │ [Sending] [Retrying] [Synced] [Needs attention]
  Stores with the most orders needing attention: [Kopi Kita Bangsar 7] …
  [search…] [Period · Today] [Platform · …] [Store · …] [Status · …] [Reason · …] Clear filters
  ┌ table panel: "23 orders"   Newest first. Select an order to view its details. ┐
  │ Status pill │ Platform │ Order no. │ Platform order ID │ Store │ Received at │ Reason │
  │ pager                                                                          │
```

The order panel follows decision 9. The empty states, waking up, the errors and the no-access screen keep their spec. They take the new variables, font and pills with no layout change.

## Documents this changes

- **[ADR-0028 §9](../../../adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui):** "The look is shadcn/ui's" becomes "the canvas's colours on shadcn/ui's parts". The bullet saying Nova brings the Geist font becomes the self-hosted Inter file, with its hash and licence.
- **[Screens spec](2026-12-15-orders-page-screens-design.md):**
  - Add the hint, the table's title, the chips' label, the strip's order and the filter toolbar.
  - The account button and its menu follow decision 7, and the menu no longer explains the role.
  - The merchant button sits beside "Orders", and the period's name moves to the right (decision 8).
  - Its rule "Colour means status, nowhere else" becomes, as the owner decided: "A filled colour means status: blue Sending, amber Retrying, green Synced, red Needs attention. A blue outline means selected or focused."
  - The status table, and the order panel's new layout (decision 9).
- **[PRD](../../../product/prd.md):** the Synced card in US-2 and [OPS-3](../../../product/prd.md#72-ops-portal-page), and the order panel in OPS-5 (decision 9).
- **[Order panel API spec](2026-12-14-order-panel-api-design.md):** "Version 2 of 3 synced to the POS" replaces "In the POS: Version 2 of 3".
- **[Open questions](../../../open-questions.md):** add Q26, when a "last order" time looks late.

## Left to the builder

- Which shadcn part renders each element: for example, whether cards stay `Button`s or become `Card`s. Either way they keep `aria-pressed`.
- Spacing, as long as the panels and the three type levels read as described.
- The radius stays Nova's; `rounded-xl` gives the canvas's 14px panels.

## How it's checked

- `dotnet build PosOrderRelay.slnx` passes with "0 Error(s)": ESLint, Prettier and TypeScript run inside it.
- Screenshots of the local page next to the canvas, for: the orders page, Needs attention picked, a disabled Store filter, the order panel, waking up, and the landing page.
- The keyboard reaches every card, filter and row, and focus is visible in blue. Nothing has a hover-only meaning.
- The font file's SHA-256 matches the value above.
