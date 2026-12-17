# Orders page screens

How the ops portal's one page looks and behaves, screen by screen. It's what the React page is built from ([PRD §7.2](../../../product/prd.md#72-ops-portal-page)). The data comes from the [API contract](2026-12-12-ops-portal-api-contract-design.md) and the [order panel API](2026-12-14-order-panel-api-design.md); this spec decides only what a person sees and does.

Every screen was designed and approved on the [design canvas](https://claude.ai/artifact/QjRKyXGFefBh6o6kYcBq3k) (board "Orders page, built up part by part"; its tweaks switch between the states below).

## Who it's for, and their jobs

Support agents first, then the engineer who is admin, then portfolio reviewers, who play support ([PRD §3](../../../product/prd.md#3-users-and-personas)). The page answers four questions, in this order:

1. Is everything OK right now?
2. How is this merchant or store doing today?
3. What happened to this order?
4. Can it be re-run? (Admins only, [M4](../../../product/prd.md#phase-1-milestones).)

## Rules for the whole page

- **One word per meaning.** The status words below are used on the cards, in the table, in the filters, in the panel and on the landing page. Nothing else uses them.
- **Times are Malaysia time, 12-hour:** "1:02 PM". Outside today, with the day: "Sun 14 Dec, 1:02 PM". The header says "Malaysia time (UTC+8)" once, so no time repeats it.
- **Platform codes are mapped to names only in React.** The API sends `grab`; the page shows "GrabFood". An unknown code is shown as it is.
- **A filled colour means status:** blue Sending, amber Retrying, green In POS, red Needs attention. **A blue outline means selected or focused.**
- **Motion is short and stops for "reduce motion".** Every animation has a still version.
- **Personal data is never placeholder text.** Examples use `name@example.com`.

## Which screen shows

React calls `GET /api/me` first. It reads app settings only, so it never wakes the database ([ADR-0023 §2](../../../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)).

| `/api/me` answers | Screen |
|---|---|
| `401` | [Landing page](#landing-page) |
| `403` | [No access](#no-access) |
| `200` | The orders page: [waking up](#waking-up) while the first load is slow, then [the page](#the-orders-page), or [an error](#errors) |

## The orders page

### Header

- **Left:** the Order Relay mark and name, and an "Ops" tag.
- **Right:** "Malaysia time (UTC+8)", the version (the deployed commit's short hash, [ADR-0028 §2](../../../adr/ops-portal/0028-ops-portal-react-page.md#2-the-page-is-a-javascript-project-in-the-solution-and-publish-puts-it-in-wwwroot)), and the **account button**: an outlined pill with the initials, the e-mail, the role ("Admin" or "Reviewer") and a chevron, so it reads as a menu like the page's others.
- **The account menu** shows the e-mail, the role's name and **Sign out** with its icon, a link to `/.auth/logout?post_logout_redirect_uri=/`. Nothing is built for sign-out; App Service does it. The menu doesn't explain what a role can do: a limit is explained where someone meets it, such as "Customer details are hidden for your role" beside hidden order data.
- The name comes from `/api/me` ([contract](2026-12-12-ops-portal-api-contract-design.md)). Roles still come from the provider ID, never the e-mail.

### Status strip

Everyone sees it. It reads in the order an order travels, with an arrow between each fact: received → processed → POS.

- "Last order received" and "Last order processed", each with its time and how long ago. No seconds and no ticking clock: the page doesn't poll. When a time should look late is [Q26](../../../open-questions.md#to-decide).
- POS health **per store**, because the breaker is per POS store. It's about right now, while the table lists orders that stopped earlier, so it only takes colour when a POS is down: plain grey "No POS down right now", or an amber pill, "POS down at 1 store right now" ("at 3 stores" for more). A green "all is well" beside stopped orders read as a contradiction.
- "Counted at" and a **Refresh** button sit together on the right. Refresh is the only way to reload.

### Title and merchant

- **"Orders" and the merchant selector share the title row**, because the merchant scopes everything below it. The selector is larger than a filter, so it isn't read as one. Its button reads "Merchant · All merchants", and screen readers hear "Merchant, All merchants". A picked merchant has the selected look, like a set filter. Its list has no counts. Merchants not set up are grouped at the bottom.
- The period's name sits on the right of the same row, for example "Today, Sunday 14 December 2026". On a narrow screen it wraps under "Orders".
- Under the row, the hint "Pick a card or a store to list those orders below."

### Cards

In journey order. Each description answers "does a person need to act?":

| Card | API key | Description |
|---|---|---|
| **All orders** | `received` | none; a divider marks it as the total |
| **Sending** | `processing` | On its way to the POS. |
| **Retrying** | `retrying` | Sending failed. Trying again by itself. |
| **In POS** | `inPos` | Saved in the POS. |
| **Needs attention** | `needsAttention` | Stopped. A person needs to check it. A "3 stuck" note appears when some are stuck. |

Cards count the scope (merchant, platform, period, store), never the status or reason filters. Picking a card sets the Status filter and clears the search. Store chips under the cards, labelled "Stores with the most orders needing attention", show those stores and their counts; picking one sets the merchant, the store and Needs attention. When some orders need attention, Needs attention is the loudest card: a red tint and a red count.

### Filters and search

Always visible, on one row that wraps, in this order. Each filter shows its name and its value, for example "Platform · All platforms", so a disabled one still reads as a full sentence. A filter that isn't "All …" (or a Period other than Today) has the selected look: the blue outline and the light blue fill.

- **Search** takes a short order no. (`GF-720`), a platform order ID or a POS order no. It respects the merchant and platform; it ignores store, status and reason. A short no. repeats every day, so it's searched in the chosen period only; the two IDs are unique, so they're searched on every day.
- **Period:** Last hour, Today, Yesterday, Last 7 days, or **Pick a date…**, which opens a calendar of Malaysian dates up to today. A picked date replaces the period (the API's `date`), and the title names it, for example "Thursday 11 December 2026". "Show 13 December" in the empty state picks a date the same way.
- **Platform:** All platforms, GrabFood.
- **Store:** only with a merchant picked. Disabled, it says "Pick a merchant at the top first".
- **Status:** All statuses; Sending, Retrying, In POS; Needs attention, then its kinds: Failed, Rejected, Waiting for setup, Stuck.
- **Reason:** only for Needs attention or Retrying. Disabled, it says "Pick Needs attention or Retrying first". It resets to All when the status stops allowing it.

Changing the merchant resets the store. **Clear filters** keeps the merchant. Each list opens below its button, never over it. One list is open at a time; Escape or a click outside closes it.

### Table

- **Columns:** Status (leftmost, for scanning) │ Platform │ Order no. (bold, not a link colour) │ Platform order ID │ Store │ Received at │ Reason.
- **Status words:** Sending, Retrying, In POS for moving and done; Failed, Rejected, Waiting for setup, Stuck for stopped.
- **The list sits in a white panel with a title** that counts what it shows: "23 orders", "1 order", or `5 orders matching "GF-720"` during a search. Beside it: "Newest first. Select an order to view its details." The pager sits inside the panel, under the rows. Its **Rows per page** list offers 10, 25 or 50, 10 by default ([shadcn's data table](https://ui.shadcn.com/docs/components/data-table#pagination-1)). Changing it goes back to page 1 and keeps the count's moment, so no number moves. The choice lives in the address as `pageSize`, and isn't saved between visits. The pager shows whenever there are more than 10 orders, so the list never disappears after picking 50.
- **A change keeps what's on screen.** A new page, page size, filter, search or Refresh keeps the cards and rows until the new answer arrives, then swaps them in place. If it takes longer than 0.3 s, the table dims and tells screen readers it's busy. Grey bars are for the first load only.
- The open order's row has the selected look: the light blue fill and a blue bar on its left edge.

**Empty states** always offer the next step:

| When | Text | Button |
|---|---|---|
| Filters match nothing | Try another card or store, or clear the filters. | Clear filters |
| No orders in the period | The latest orders are from Saturday 13 December 2026. | Show 13 December |
| Search finds nothing | No order matches "GF-999". An order no. such as GF-720 repeats every day, so it is searched in the chosen period only. Platform order IDs and POS order numbers are searched on every day. | Clear search |

### Order panel

Opens over the right of the page, **from the top of the window to the bottom**, 520 px wide. Escape closes it.

- **Header:** the platform, order no. and status, and the platform order ID.
- **What to do:** a banner from the catalog: the action, or for a stuck order "This order stopped moving. Escalate to engineering."
- **Details:** store, received at, reason with its explanation, who fixes it, re-run. When an order has more than one version: **In the POS: Version 2 of 3**, with "Version 3 is on its way" in amber while the POS is behind. The numbers come from the API's `syncedVersion` and `version`.
- **Tabs:** Timeline │ Order data (arrow keys move between them).
  - **Timeline:** each step with its time. An edit on the platform is its own step, "Edited on GrabFood", with "View order data" under it. A waiting order ends "Being sent to the POS: Version 3. The POS still has version 2."
  - **Order data:** a version dropdown, newest first ("3 of 3, latest, 1:02 PM", "2 of 3, in the POS, …"), the JSON, and **Copy**, which copies what the person sees ([OPS-7](../../../product/prd.md#72-ops-portal-page)). For a masked role: "Customer details are hidden for your role. Admins see them in full."
- Copy buttons answer in place: "Copied", or "Couldn't copy" if the browser refuses.

## Waking up

When the first load takes longer than usual, after a quiet period ([NFR-2](../../../product/prd.md#77-non-functional-requirements)).

- **A loading skeleton at once:** the header is real (it comes from `/api/me`); strip values, the merchant, card numbers, filters and table rows are grey bars. Titles, card names and column headers stay real. The bars pulse, except under "reduce motion".
- **After 3 seconds**, one line: "Waking up after a quiet period. This can take up to 90 seconds. The page fills in by itself, so there's no need to refresh."
- After **2 minutes** with no answer, the page gives up and shows the timeout error.

## Errors

The strip says "Not loaded". **Try again** shows the skeleton, then the result.

| | Timeout (no answer in 2 minutes) | Server error |
|---|---|---|
| Picture | Our own plug and socket drifting apart once, then still | The "Server error" animation by Smashing Stocks ([LottieFiles](https://lottiefiles.com/free-animation/server-error-vImR1iKuAE), Lottie Simple License), bundled, never loaded from their site |
| Title | We couldn't load the orders | Something went wrong on our side |
| Text | The system didn't answer within 2 minutes. Check your internet connection, then try again. If it keeps happening, tell engineering. | The orders couldn't be loaded. Try again. If it keeps happening, send engineering the reference below. |
| Reference | none | the Problem Details `traceId`, with Copy |

The animation says "500 Server Error", so it's used for server errors only. It plays with [`@lottiefiles/dotlottie-react`](https://docs.lottiefiles.com/en/runtimes/distributions/react/v0.x); React stops it under "reduce motion" itself.

**A crash in the page itself,** when our own code fails while drawing, replaces the whole page with "This page stopped working": "Something went wrong in the page itself. Reload the page to try again. If it keeps happening, tell engineering what you were doing when it stopped." One button, **Reload page**. No reference, because nothing reached the server and the page reports nothing yet ([PRD future considerations](../../../product/prd.md#future-considerations-p2)).

## No access

Signed in, but not allowed in: not an admin while `AllowPublicReviewers` is `false` ([ADR-0023 §2](../../../adr/ops-portal/0023-ops-portal-security.md#2-roles-in-the-portal)).

- The header keeps the name, time and version. The account menu and the strip are hidden: `/api/me` answered `403`, so the page knows no e-mail or role, and nothing else loads.
- A still padlock, "This account doesn't have access", and: "You're signed in, but only approved accounts can open the portal right now. If you used the wrong account, sign out and sign in with another one. If you need access, ask the portal's owner."
- One button, **Sign out**. No Try again (a retry can't change a setting) and no reference (nothing broke).

## Landing page

What an anonymous visitor sees ([ACC-1](../../../product/prd.md#74-access-and-roles)). It reads as the real internal tool, with one line for demo visitors. It shows no live numbers, because an anonymous request must never touch the database ([ADR-0023 §1](../../../adr/ops-portal/0023-ops-portal-security.md#1-people--ops-portal-sign-in-bff-and-csrf)).

- **A dark band (`#111827`) fills the window**, with its own header row (mark, name, "Ops", version) above a hairline.
- **Two columns,** stacking on narrow screens:
  - **Left:** "Every delivery order, / followed into the POS.", then "See where each order is, why one didn't make it, and what to do next.", then **Sign in with Microsoft** in Microsoft's light style with its unchanged logo ([Microsoft's branding guidelines](https://learn.microsoft.com/entra/identity-platform/howto-add-branding-in-apps)), linking to `/.auth/login/aad?post_login_redirect_uri=/`, then "Demo: sign in with any work, school or personal Microsoft account. The orders are simulated."
  - **Right:** the order route, drawn in our own SVG and CSS. Three stops on a line: Delivery app (a generic phone, never the platform's logo or colours), Order Relay (the portal's mark, which pulses as an order passes) and Restaurant POS (a till, with a green tick when an order arrives). Order chits, white receipts with a torn edge, travel along it in a 9-second loop, their status word changing Received → Sending → In POS. Once a loop the POS shows "POS busy", and one chit waits below the relay as **Retrying** with an amber ring, then goes through.
- **Reduce motion:** a still frame with one chit at each stage. **Screen readers:** the route is hidden and one sentence describes it.
- **Footer** in the band: "GrabFood is simulated from its public Partner API documentation. This project isn't affiliated with Grab, and the POS is a mock."

## Not decided here

- The API fields these screens need: `/api/me`'s name in the [API contract](2026-12-12-ops-portal-api-contract-design.md), and `syncedVersion` in the [order panel API](2026-12-14-order-panel-api-design.md).
- How the React code is organised and tested: the React plan.
