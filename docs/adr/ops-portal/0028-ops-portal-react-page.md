# ADR-0028: Ops portal: the React page's build, code layout and calls to the API

- **Status:** Accepted
- **Date:** 2026-12-15. Revised 2026-12-15: the look and the parts come from shadcn/ui (§9), and the header's version is the commit (§2). Revised 2026-12-17: shadcn/ui's CLI runs from its pinned version, Claude Code gets shadcn/ui's skill, the look follows the design canvas, the font is Inter, with one look in every column (§9), and a new list loads behind the old one (§4). Revised 2026-12-18: the skill's copy keeps only the files that apply here (§9); dark mode, and a contrast check in the build (§7, §9).
- **Deciders:** Project owner

## Context

[ADR-0014 §1](0014-ops-portal.md#1-a-separate-app-on-the-free-app-service-f1-plan) makes the page **React + TypeScript**, served by the ops app from the same origin, and thin. [ADR-0024](../general/0024-monorepo-layout.md) puts it in `ops-portal/src/web/`. [ADR-0027 §6](0027-ops-portal-code-structure.md#6-the-contract-with-the-react-page) commits the API's OpenAPI document for the page to generate its types from. The screens are in the [screens spec](../../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md). This ADR decides the rest: the build tool, how the built page reaches Azure, how the types are made, how the page fetches, how it keeps its filters, how its code is laid out, how its style is checked, and where its look and parts come from.

**Forces**
- **The backend already exists.** The ops app reads the sign-in headers, checks roles, queries SQL and masks data ([ADR-0027](0027-ops-portal-code-structure.md)). The page needs no server of its own.
- **The deploy uploads one folder** ([deploy.yml](../../../.github/workflows/deploy.yml), `dotnet publish ops-portal/src/OpsPortal.Api`). Azure builds nothing, so the built page must be in that folder.
- **Every call can cost a database wake** ([ADR-0008](../general/0008-zero-cost-hosting.md)). Nothing may poll, and one page load wakes the database at most once ([ADR-0014 §2](0014-ops-portal.md#2-one-page-loaded-on-demand)).
- **Anything the local build can check, it must**, like `.editorconfig` today.
- **One page, one address in Phase 1.** The landing page, no access and the orders page are chosen by the `/api/me` answer ([screens](../../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#which-screen-shows)), not by the path. Only the query string changes. Phase 2 adds the Assistant page ([ADR-0014 §2](0014-ops-portal.md#2-one-page-loaded-on-demand)).
- **The owner is new to React**, so fewer libraries is better.

## Decision

### 1. Vite builds the page

- **Vite turns the `.tsx` files into plain `index.html`, JavaScript and CSS**, scaffolded from its `react-ts` template ([Vite](https://vite.dev/guide/), [React: build from scratch](https://react.dev/learn/build-a-react-app-from-scratch)).
- **On a laptop, Vite's dev server serves the page** and reloads it on save, and passes `/api` calls to the ops app, so the browser sees one origin as in Azure.
- **Nothing of Vite runs in Azure.** The ops app on App Service is the only server.

### 2. The page is a JavaScript project in the solution, and publish puts it in `wwwroot`

Microsoft's React and ASP.NET Core template does this ([Learn](https://learn.microsoft.com/visualstudio/javascript/tutorial-asp-net-core-with-react)):

- `ops-portal/src/web/` is an `.esproj` project, built by the `Microsoft.VisualStudio.JavaScript.Sdk` MSBuild SDK, whose version is set in `global.json` ([ADR-0001](../general/0001-platform-and-runtime.md#decision) decision 3). npm package versions live in `package.json` and its lock file.
- **`OpsPortal.Api` references it** with `ReferenceOutputAssembly` set to `false`: it's built first, and there's no DLL.
- **`dotnet build PosOrderRelay.slnx` also runs `npm install` and `npm run build`** ([JavaScript project system](https://learn.microsoft.com/visualstudio/javascript/javascript-project-system-msbuild-reference)), so a TypeScript error fails the build like a C# error, locally and in CI.
- **`dotnet publish` copies the built page into the API's `wwwroot`**, so the existing deploy uploads the API and the page together. `wwwroot` is build output and isn't committed.
- **The solution file marks the project `<Build />`.** `.slnx` doesn't build a project type it doesn't know unless told to.
- **The .NET version guard skips `.esproj` projects.** The JavaScript SDK sets a placeholder .NET version but compiles no .NET ([ADR-0001](../general/0001-platform-and-runtime.md#decision)).
- **Node's version lives in `ops-portal/src/web/.nvmrc`**, which the workflows' `setup-node` step reads, as `global.json` pins .NET.
- **The ops app serves `wwwroot` with `UseDefaultFiles`, `UseStaticFiles` and `MapStaticAssets`**, as Learn shows for .NET 9 and later ([Learn](https://learn.microsoft.com/aspnet/core/fundamentals/static-files#serve-default-documents)). The page has one address, so nothing falls back to `index.html`, and an unknown `/api` route still answers 404.
- **The header shows the deployed commit's short hash as the version.** `deploy.yml` sets `VITE_APP_VERSION` before the build, and Vite bakes it into the page ([Vite](https://vite.dev/guide/env-and-mode)). A laptop build says "Local build".
- **`dotnet run` on the API also starts Vite's dev server**, so one command starts both. `Microsoft.AspNetCore.SpaProxy` does it, switched on only by the launch profile's `ASPNETCORE_HOSTINGSTARTUPASSEMBLIES`, so nothing of it runs in Azure. The API's address then redirects to Vite's.

### 3. Types come from the OpenAPI document, and calls go through openapi-fetch

- **openapi-typescript turns `OpsPortal.Api.json` into a types file** during the build ([openapi-typescript](https://openapi-ts.dev/introduction)). It makes types only, so nothing is added to what the browser downloads. The types file is generated, not committed: the committed contract is `OpsPortal.Api.json`.
- **The page builds before the API**, because the API references it, so it reads the committed document. On a laptop a DTO change reaches the page on the next build. In CI the drift check already fails if the committed document is out of date ([ADR-0027 §6](0027-ops-portal-code-structure.md#6-the-contract-with-the-react-page)).
- **openapi-fetch makes every call typed**: the path, its parameters and the answer are checked against those types ([openapi-fetch](https://openapi-ts.dev/openapi-fetch/), about 6 kB). A renamed or misspelled field, a wrong URL or a missed `null` fails the build.
- No Axios: openapi-fetch wraps the browser's own `fetch`.
- The openapi-typescript project says it's in maintenance mode. That's accepted: what it produces is plain types, which keep working.

### 4. One small hook makes every call

- **`useApi`, built on React's `useEffect`, makes a call once after the screen first draws**, and again only when its input changes or Refresh is pressed. It holds loading, error and data, and cancels the call when the screen goes away.
- **A call gives up after 2 minutes** (`AbortSignal.timeout`), so the page can show the timeout error ([screens](../../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#errors)).
- **Nothing is cached.** Closing an order panel keeps the list already on screen. Opening one fetches it fresh. Refresh fetches the cards and rows again and replaces them.
- **A new list loads behind the old one.** When a filter, the page or its size changes, `useOrders` keeps the last cards and rows on screen until the new ones arrive, and the table dims if that takes longer than 0.3 s. Grey bars are for the first load only, so the page never blanks out between pages ([screens](../../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md#table)).
- **No retries and no refetch on returning to the tab.** In development, React's Strict Mode runs the first call twice on purpose. That doesn't happen in the production build ([React](https://react.dev/reference/react/StrictMode)).

### 5. Filters and the open order live in the URL, through a small hook

- **`useFilters` reads the filters from the query string**, writes them back with `history.pushState` without reloading the page, and follows Back and Forward through the `popstate` event. The query string carries `GET /api/orders`'s own parameters ([`OrdersRequestDto`](../../../ops-portal/src/OpsPortal.Api/Models/OrdersRequestDto.cs)), so a link, F5 and Back keep the view.
- **An open order panel is in the URL as `order=<platform>/<platformOrderId>`**, so a link opens straight onto that order and Back closes the panel. `platform` is already a list filter, hence its own name. `useFilters` leaves `order` out of the list call, so opening or closing a panel never reloads the list.

### 6. Code layout: folders by pattern, like the API

**Phase 2 Assistant.** The signed-in portal opens the Assistant from navigation or an order panel. Presets send their question to the portal API. The order shortcut attaches the order for the current visit and waits for a question. The page shows the API's answer, source links, and remaining allowance. The sidebar lists the user's saved chats and opens a transcript on selection. A development-only layout preview opens with a sample identity and no API calls. The animated receipt printer respects reduced motion. See [the document lookup decision](0031-assistant-document-lookup.md) and [local Gemini setup](../../engineering/developer-experience.md#connecting-gemini-to-the-local-demo).

```
ops-portal/src/web/src/
├── main.tsx       starts React
├── App.tsx        calls /api/me and picks the screen
├── screens/       one file per whole screen
├── components/    the pieces of a screen
│   └── ui/        shadcn/ui's parts, copied in by its CLI (§9)
├── lib/           helpers with no React: time formatting, and shadcn/ui's class-name helper (§9)
├── hooks/         useApi, useFilters, and one per part of the page
└── api/           the openapi-fetch client and the generated types
```

- **Folders are named after the pattern they hold**, as in the API ([ADR-0027 §1](0027-ops-portal-code-structure.md#1-controller--service--repository-in-five-folders)). Any other folder appears with its second file.
- **A screen calls the hooks it needs and passes the results down.** It holds no logic, like a controller.
- **A component gets everything through its props and only draws.** It never calls the API.
- **A hook decides what to fetch and when. Only hooks use `api/`**, so the rule of one wake per page load is checked in one folder.
- **`api/` is the only code that knows the API's URLs.** The sign-in and sign-out addresses belong to App Service, so the screens that link to them hold them.
- **`.ts` files hold logic, `.tsx` files draw.**

### 7. ESLint, React's hook rules and Prettier fail the build

- **ESLint with `eslint-plugin-react-hooks`**, the React team's own rules, in its recommended set ([React](https://react.dev/reference/eslint-plugin-react-hooks)). `rules-of-hooks` catches a hook called inside an `if`, and `exhaustive-deps` an effect with the wrong inputs, which could call the API on every redraw.
- **Prettier formats the code**, and `eslint-config-prettier` turns off the ESLint rules it would fight, as Prettier advises ([Prettier](https://prettier.io/docs/integrating-with-linters)). Vite's template ships Oxlint instead, which is replaced.
- **TypeScript stays on 5.9**, the newest version every tool accepts: typescript-eslint takes `>=4.8.4 <6.1.0` and openapi-typescript `^5.x`. Vite's template now uses TypeScript 7, the new compiler. Moving up waits for both tools.
- **`strict` is on**, so TypeScript checks `null`.
- **The npm `build` script runs ESLint and `prettier --check` before Vite**, so `dotnet build` fails on either (§2), like `.editorconfig` for C#.
- **A contrast check fails the build too.** It reads the colour sets in `index.css` and fails when a listed colour pair is under WCAG 2.2 AA (4.5:1 for words, 3:1 for edges, outlines and icons), or when `.dark` or `.ink` leaves out a colour. Its own tests run on Node's built-in runner, so it adds no package ([dark mode spec, decision 5](../../superpowers/ops-portal/specs/2026-12-18-dark-mode-design.md#5-proof-a-contrast-check-in-the-build-and-a-walk-through-in-chrome)).
- **What a tool can't check is in [the React code style](../../../.claude/rules/react-code-style.md)**: no `? :`, one step per line, `function` declarations, no `any`.

### 8. No React tests in this iteration

- The page is built first. Its tests are chosen and added once the page's code is done ([Q10](../../open-questions.md#to-decide)).
- Until then, the build still checks the page's types against the API (§2, §3), and the API's own tests stay as they are ([ADR-0027 §7](0027-ops-portal-code-structure.md#7-tests)).

### 9. The look and every part come from shadcn/ui

- **shadcn/ui's CLI copies each part's code into `src/components/ui/`**, where it's ours to change ([shadcn/ui: Vite](https://ui.shadcn.com/docs/installation/vite)). A part is added when a screen first needs it, with `npx shadcn add <name>`.
- **The CLI always runs from the version `package-lock.json` pins**, as `npx shadcn`, never `npx shadcn@latest`, which fetches whatever npm holds that day. It's updated like any other package.
- **Its parts are built on Radix**, which handles the keyboard and screen readers for the dropdown, the order panel and the menu, **and styled with Tailwind CSS**, through its Vite plugin.
- **`shadcn init` set it up with the Radix base and the Nova preset**, with Lucide icons. [`components.json`](../../../ops-portal/src/web/components.json) records the choice.
- **The font is Inter, from its official file**, `InterVariable.woff2` v4.1 ([rsms.me/inter](https://rsms.me/inter/)), committed in `src/assets/fonts/` with its OFL-1.1 licence, SHA-256 `693b77d4f32ee9b8bfc995589b5fad5e99adf2832738661f5402f9978429a8e3`. It's bundled into the page, never loaded from another site. **Every column reads as one font.** IDs, times and counts turn on only even-width digits (`tabular-nums`), never alternate letter shapes, which read as a second font next to plain text.
- **The design canvas sets the layout, the words and the look.** The layout and the words are in the [screens spec](../../superpowers/ops-portal/specs/2026-12-15-orders-page-screens-design.md). Its colours are mapped onto shadcn/ui's variables in `index.css`, and the status colours are named variables used through `Badge` variants ([redesign spec](../../superpowers/ops-portal/specs/2026-12-17-portal-redesign-design.md)).
- **Dark mode uses shadcn/ui's class approach.** `next-themes`, which shadcn/ui's toast already needs, puts `dark` on `<html>` from the person's pick, kept in the browser. A small script, `public/mode.js`, loaded first in `index.html`, sets it before the page draws, so a dark page doesn't flash white. The header and the landing band use their own class, `.ink`, so they look the same in both modes ([dark mode spec](../../superpowers/ops-portal/specs/2026-12-18-dark-mode-design.md)).
- **`components/ui/` and `lib/utils.ts` stay where the CLI writes them**, so `shadcn add` keeps working. ESLint and Prettier check them, but the [React code style](../../../.claude/rules/react-code-style.md) doesn't apply to them. Our own components use them.
- **Imports name `src/` as `@/`**, set in both tsconfigs and `vite.config.ts`, as the install needs.
- **Claude Code gets shadcn/ui's own skill**, copied into [`ops-portal/src/web/.claude/skills/shadcn/`](../../../ops-portal/src/web/.claude/skills/shadcn/SKILL.md) with `npx skills add shadcn-ui/ui --skill shadcn -p -a claude-code --copy` ([shadcn/ui: Skills](https://ui.shadcn.com/docs/skills)). `skills-lock.json` records its source and commit. ESLint and Prettier skip it.
- **Our copy changes two things the skills.sh audits flagged** ([Socket](https://skills.sh/shadcn-ui/ui/shadcn/security/socket), [Snyk](https://skills.sh/shadcn-ui/ui/shadcn/security/snyk)): it runs no command by itself when it loads, and it pre-approves no shadcn command, so each one still asks first. `npx skills update` brings both back, so they're made again after an update.
- **Our copy keeps only the files that apply here:** `SKILL.md`, `cli.md`, `customization.md` and the base-vs-radix, composition, forms, icons and styling rules. It drops what this page never uses: OpenAI's agent settings, shadcn's own evals and icons, and the guides for the MCP server, registries, chat screens, the UI SDK base and building a design system from a DESIGN.md, with their sample code, the links to them and the description's mention of them. `npx skills update` brings those back too, so they're removed again after an update.
- **The shadcn MCP server isn't used.** The CLI searches and adds parts the same way and needs nothing set up ([shadcn/ui: MCP](https://ui.shadcn.com/docs/mcp)).

## Options considered

| Decision | Chosen | Rejected, and why |
|---|---|---|
| Build tool | Vite | **Next.js:** its value is its own Node server, which would be a second backend beside the ops app on F1. Its static export drops cookies, redirects, middleware and server actions ([Next.js](https://nextjs.org/docs/app/guides/static-exports)), leaving a heavier Vite. **React Router in framework mode:** framework conventions for a one-address page. |
| Getting the page into Azure | `.esproj` in the solution | **npm steps in the workflows:** `dotnet build` wouldn't check the TypeScript, and two workflows would repeat the same steps. |
| API types | openapi-typescript + openapi-fetch | **Types only, with our own fetch helper:** wrong URLs aren't caught. **Orval or Kiota:** generated client code shipped to the browser, more than the page needs. |
| Fetching | Our own `useApi` | **TanStack Query:** its defaults refetch on returning to the tab and on reconnect, and retry three times ([TanStack](https://tanstack.com/query/latest/docs/framework/react/guides/important-defaults)). Each could wake the database, so they'd all be switched off. |
| URL state | Our own `useFilters` | **React Router:** a full router for one address. |
| Code layout | Folders by pattern | **Folders by screen:** suits many screens. This page has one main screen, so one folder would hold nearly everything. |
| Look and parts | shadcn/ui | **Our own CSS and parts:** we'd build the keyboard and screen-reader behaviour of the dropdown, panel and menu ourselves. **A packaged component library:** its parts ship as a dependency we can't edit, and its look changes only through its theme. |
| Lint and format | ESLint + React's plugin + Prettier | **Biome:** one tool with the same two hook rules, but its own copy of them. **The template's Oxlint:** checking effect inputs isn't confirmed. |

## Consequences

- One `dotnet build` checks C# and TypeScript, and one `dotnet run` starts the app. CI needs Node, which the `ubuntu-24.04` runner has, and every solution build runs npm.
- A contract change shows up three times in a pull request: the DTO, `OpsPortal.Api.json`, and the React code the compiler made you change.
- shadcn/ui's parts are code in our repository. A fix shadcn/ui makes later reaches us only when we add the part again.
- `useApi` and `useFilters` are our code, without tests until Q10 is answered.
- The page's URL documents the orders endpoint's parameters. How fast one signed-in person may call the API is [Q25](../../open-questions.md#to-decide).

## Action items

1. [ ] Scaffold `ops-portal/src/web/` with Vite's `react-ts` template and make it an `.esproj` referenced by `OpsPortal.Api`.
2. [ ] Swap the template's Oxlint for ESLint with React's hook rules and Prettier, run by the `build` script.
3. [ ] Serve `wwwroot` and fall back to `index.html` in `Program.cs`.
4. [ ] Generate the types from `OpsPortal.Api.json` in the build.
5. [ ] Check that `deploy.yml` publishes the page, and that the portal opens in Azure.
