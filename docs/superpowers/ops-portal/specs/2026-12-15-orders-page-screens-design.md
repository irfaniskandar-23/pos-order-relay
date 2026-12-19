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

- **One word per meaning.** The [status words](#statuses) are used on the cards, in the table, in the filters, in the panel and on the landing page. Nothing else uses them. The page says "attempt", never "try"; the API's field names (`tryCount`, `tryNumber`, `nextTryAt`) stay as they are.
- **Times are Malaysia time, 12-hour:** "1:02 PM". Outside today, with the day: "Sun 14 Dec, 1:02 PM". The order panel adds seconds, "2:37:04 PM", because attempts are seconds apart. The header says "Malaysia time (UTC+8)" once, so no time repeats it.
- **Platform codes are mapped to names only in React.** The API sends `grab`; the page shows "GrabFood". An unknown code is shown as it is.
- **A filled colour means status, in light and dark mode:** blue Sending, amber Retrying, green Synced, red Needs attention. **A blue outline means selected or focused.**
- **Motion is short and stops for "reduce motion".** Every animation has a still version.
- **Personal data is never placeholder text.** Examples use `name@example.com`.

## Statuses

One word, icon, colour and meaning per status, the same on the cards, in the table, in the status filter and in the order panel. The icons are Lucide's.

| Status | Order status | Icon | Colour | Meaning |
|---|---|---|---|---|
| **Sending** | `RECEIVED`, `QUEUED` | `send` | blue | Delivery to the POS is in progress. |
| **Retrying** | `RETRY_SCHEDULED` | `rotate-cw` | amber | An attempt failed. An automatic retry is scheduled. |
| **Synced** | `COMPLETED` | `circle-check` | green | The POS order matches the latest order version. |
| **Failed** | `FAILED` | `circle-x` | red | Automatic attempts ended without syncing. Action required. |
| **Rejected** | `REJECTED` | `ban` | red | Refused by the POS or by order validation. Retrying will not help. |
| **Setup required** | `REQUIRE_SETUP` | `settings` | red | The store must be set up before the order can be sent. |
| **Stuck** | any moving status, when late | `clock-exclamation-point` | solid red | A scheduled attempt is overdue. |

Failed and Rejected can come from the POS or from the relay itself, so wherever a reason is shown, its source is shown too.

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
- **Right:** "Malaysia time (UTC+8)", the version (the deployed commit's short hash, [ADR-0028 §2](../../../adr/ops-portal/0028-ops-portal-react-page.md#2-the-page-is-a-javascript-project-in-the-solution-and-publish-puts-it-in-wwwroot)), the **mode button**, a moon (a sun in dark mode) that switches between light and dark with one click ([dark mode spec](2026-12-18-dark-mode-design.md#1-a-moon-button-in-the-header-picks-the-mode)), and the **account button**: an outlined pill with the initials, the e-mail, the role ("Admin" or "Reviewer") and a chevron, so it reads as a menu like the page's others.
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

In journey order. Each description answers "does a person need to act?", and the first three are their [status's meaning](#statuses):

| Card | API key | Description |
|---|---|---|
| **All orders** | `received` | none; a divider marks it as the total |
| **Sending** | `processing` | Delivery to the POS is in progress. |
| **Retrying** | `retrying` | An attempt failed. An automatic retry is scheduled. |
| **Synced** | `inPos` | The POS order matches the latest order version. |
| **Needs attention** | `needsAttention` | Stopped. Action required. A "3 stuck" note appears when some are stuck. |

Cards count the scope (merchant, platform, period, store), never the status or reason filters. Picking a card sets the Status filter and clears the search. Store chips under the cards, labelled "Stores with the most orders needing attention", show those stores and their counts; picking one sets the merchant, the store and Needs attention. When some orders need attention, Needs attention is the loudest card: a red tint and a red count.

### Filters and search

Always visible, on one row that wraps, in this order. Each filter shows its name and its value, for example "Platform · All platforms", so a disabled one still reads as a full sentence. A filter that isn't "All …" (or a Period other than Today) has the selected look: the blue outline and the light blue fill.

- **Search** takes a short order no. (`GF-720`), a platform order ID or a POS order no. It respects the merchant and platform; it ignores status and reason. A short no. repeats across merchants, stores and days, so it's also searched in the chosen store and period only; the two IDs are unique, so they're searched in every store, on every day.
- **Period:** Last hour, Today, Yesterday, Last 7 days, or **Pick a date…**, which opens a calendar of Malaysian dates up to today. A picked date replaces the period (the API's `date`), and the title names it, for example "Thursday 11 December 2026". "Show 13 December" in the empty state picks a date the same way.
- **Platform:** All platforms, GrabFood.
- **Store:** only with a merchant picked. Disabled, it says "Pick a merchant at the top first".
- **Status:** All statuses; Sending, Retrying, Synced; Needs attention, then its kinds: Failed, Rejected, Setup required, Stuck. Each status shows its pill's icon in its colour, and Needs attention the red `circle-exclamation-point` of the action box, so an option matches the pill it lists. Only the icon is coloured; the words stay dark. The picked one shows its icon in the filter's button too.
- **Reason:** only for Needs attention or Retrying. Disabled, it says "Pick Needs attention or Retrying first". It lists only the reasons that can explain the picked status, so Failed never offers "The POS rejected the order". It resets to All when the status stops allowing it, or when the picked reason can't explain the new status.

Changing the merchant resets the store. **Clear filters** keeps the merchant. Each list opens below its button, never over it. One list is open at a time; Escape or a click outside closes it.

### Table

- **Columns:** Status (leftmost, for scanning) │ Platform │ Order no. (bold, not a link colour) │ Platform order ID │ Merchant │ Store │ Received at │ Reason.
- **Merchant shows only when no merchant is picked,** because one order no. can belong to several merchants. An order whose store isn't set up shows "Not set up" in grey. Once a merchant is picked, every row is theirs, so the column hides.
- **Status:** a pill with the [status's](#statuses) icon and word.
- **The list sits in a white panel with a title** that counts what it shows: "23 orders", "1 order", or `5 orders matching "GF-720"` during a search. Beside it: "Newest first. Select an order to view its details." The pager sits inside the panel, under the rows. Its **Rows per page** list offers 10, 25 or 50, 10 by default ([shadcn's data table](https://ui.shadcn.com/docs/components/data-table#pagination-1)). Changing it goes back to page 1 and keeps the count's moment, so no number moves. The choice lives in the address as `pageSize`, and isn't saved between visits. The pager shows whenever there are more than 10 orders, so the list never disappears after picking 50.
- **A change keeps what's on screen.** A new page, page size, filter, search or Refresh keeps the cards and rows until the new answer arrives, then swaps them in place. If it takes longer than 0.3 s, the table dims and tells screen readers it's busy. Grey bars are for the first load only.
- The open order's row has the selected look: the light blue fill and a blue bar on its left edge.

**Empty states** always offer the next step:

| When | Text | Button |
|---|---|---|
| Filters match nothing | Try another card or store, or clear the filters. | Clear filters |
| No orders in the period | The latest orders are from Saturday 13 December 2026. | Show 13 December |
| Search finds nothing | No order matches "GF-999". An order no. such as GF-720 repeats every day, so it is searched in the chosen store and period only. Platform order IDs and POS order numbers are searched on every day. | Clear search |

### Order panel

Opens over the right of the page, **from the top of the window to the bottom**, 520 px wide. It slides in from the right edge in 0.3 s and out in 0.2 s; under "reduce motion" it only fades. Escape or Back closes it. The [panel canvas](https://claude.ai/artifact/WDDz5UQ3WrSU7gs8DVjPja) draws it for nine cases.

Top to bottom, in the order a support agent asks: what state is it in, why, what do I do, and what happened.

1. **Header:** the platform's logo and the order no. ("GF-049") as the title. No status pill: the summary says it.
   - Under it, 8 px apart, the platform order ID as a field, like the summary's: "Platform order ID" small and grey above "261217-DEMO0049" in dark text, with a borderless **Copy** beside it. It's what's pasted into a support chat or a search, so it reads as a value, not as the title's subtitle.
   - The logo's alt text is the platform's name, so the panel is still announced as "GrabFood GF-049". A platform without a logo shows its name.
   - GrabFood's is Grab's green horizontal logo for screens, unchanged, from the [GrabFood brand centre](https://merchant.grab.com/en-my/brand-centre/grabfood): `GrabFood_Final_Logo_RGB_green_horizontal-01.png` in its `GrabFoodLogos.zip`, SHA-256 `4035db5c70862c624d57ad56f159ffdb3edbe4d4fed5d3340d7de9458178b0c3`. GrabFood and its logo are Grab's trademarks; the portal uses them only to name the platform an order came from.
2. **Summary,** in a grey box:
   - The status's icon tile and its word in its colour, then one line:
     - Synced: "Order synced to the POS.", or "Version 2 of 2 synced to the POS." when there's more than one version.
     - Sending: "Delivery to the POS is in progress."
     - Any other status: **Reason**, the catalog's title for `Orders.ReasonCode`, and **Source**, from the latest result's `PosCall`: "POS" when it answered, "POS (no answer)", or "Order relay (POS not called)". Stuck adds "The next attempt did not start on time." above them.
   - A bold note, when it applies: "Version 2 not synced. Version 1 remains in the POS." when the POS has an older version, or "Delivery unconfirmed. The POS may have saved the order." when the order failed with `TIMEOUT`.
   - Three fields, stored times only. The first shows the date under its time; an empty field shows "—".

     | Status | First | Second | Third |
     |---|---|---|---|
     | Synced | Received | Synced to POS | Duration |
     | Sending, Setup required | Received | Synced to POS | Duration |
     | Retrying | Received | Last attempt | Next attempt |
     | Stuck | Received | Last attempt | Next attempt due |
     | Failed | Received | Stopped | Duration |
     | Rejected | Received | Rejected | Duration |

     With more than one version, "Received" becomes "Version 2 received", the latest version's time. Duration is the time between the first two fields. Nothing is counted from now: the page doesn't poll ([ADR-0028 §4](../../../adr/ops-portal/0028-ops-portal-react-page.md#4-one-small-hook-makes-every-call)), so such a number would be stale.
3. **Action box,** in red, only when a person must act: Failed, Rejected, Setup required and Stuck, and Retrying when the catalog says to fix the cause first.
   - The catalog's explanation. Under it, the latest result's `ErrorDetail` when there is one: "Message from the POS" when the POS answered, "Detail" when it wasn't called.
   - **Recommended action:** the catalog's action. A Stuck order says "The order stopped moving. Its next step is overdue." and "Escalate to engineering."
   - **Responsible team:** Engineering, Support or Merchant, from the catalog.
   - **Re-run order,** for admins, on Failed and Rejected orders ([RUN-1](../../../product/prd.md#73-re-run)): filled when the catalog says the order can be re-run now, outlined when the cause must be fixed first.
4. **Tabs:** Journey │ Order data (arrow keys move between them), with a **Technical details** switch on the right. The switch starts off each time the panel opens.
   - **Journey:** Time │ Event │ Duration, **oldest first**, so it reads in the order things happened. Each row has an icon on a line.
     - "Received from GrabFood"; for version 2 on, "Update received from GrabFood". Each has a green tick, since the relay has the order, and "View order data" under it.
     - "Synced to the POS" with the POS order number, or "Rejected by the POS" or "Delivery to the POS failed" with the reason's title. When a version has more than one attempt, counting one still to come, each is numbered instead: "Attempt 1 failed", "Attempt 2 synced". Its duration is the POS call's, `PosCallDurationMs`. A call that didn't count as an attempt says "Sent to the POS, not counted as an attempt".
     - "Automatic retries stopped" and "3 attempts made." after the attempt that failed the order.
     - When the POS wasn't called: "Rejected by order validation" or "On hold", with the reason's title and "No attempt made."
     - Each re-run, at its time: "Re-run requested by an admin", or why it wasn't done.
     - The next step, last: "Attempt 2 scheduled" at `nextTryAt`, "Attempt 2 overdue" when Stuck, or "Sending to the POS" and "Sends automatically after setup" with "—" for the time.
     - A row on a later day than the first shows its date under the time.
     - **More than one version:** each earlier version folds into one row, such as "Version 1 (original order) synced", with its last time, how long it took, and "Show 2 events" to open it. The latest version is open under "Version 2 (latest)".
   - **Technical details** adds the HTTP status, the call's milliseconds and the raw error under each attempt, and shows each queued message with its type (`NEW_ORDER`, `RETRY`, …). It's for engineers; every role can turn it on.
   - **Order data:** a version dropdown, newest first ("3 of 3, latest, 1:02 PM", "2 of 3, synced, 12:58 PM"), the JSON, and **Copy**, which copies what the person sees ([OPS-7](../../../product/prd.md#72-ops-portal-page)). For a masked role: "Customer details are hidden for your role. Admins see them in full."
5. **Details:** Merchant, Store and POS order number. A store that isn't set up shows "GrabFood store ID" and the platform's store ID instead.

Copy buttons answer in place: "Copied", or "Couldn't copy" if the browser refuses.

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
  - **Right:** the order route, drawn in our own SVG and CSS. Three stops on a line: Delivery app (a generic phone, never the platform's logo or colours), Order Relay (the portal's mark, which pulses as an order passes) and Restaurant POS (a till, with a green tick when an order arrives). Order chits, white receipts with a torn edge, travel along it in a 9-second loop, their status word changing Received → Sending → Synced. Once a loop the POS shows "POS busy", and one chit waits below the relay as **Retrying** with an amber ring, then goes through.
- **Reduce motion:** a still frame with one chit at each stage. **Screen readers:** the route is hidden and one sentence describes it.
- **Footer** in the band: "GrabFood is simulated from its public Partner API documentation. This project isn't affiliated with Grab, and the POS is a mock."

## Not decided here

- The API fields these screens need: `/api/me`'s name in the [API contract](2026-12-12-ops-portal-api-contract-design.md), and `syncedVersion` in the [order panel API](2026-12-14-order-panel-api-design.md).
- How the React code is organised and tested: the React plan.
