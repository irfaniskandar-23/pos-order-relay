---
paths:
  - "**/*.ts"
  - "**/*.tsx"
---

# React and TypeScript code style

The same aim as the [C# code style](code-style.md): a function reads as a list of steps. ESLint and Prettier check what they can, and fail the build ([ADR-0028](../../docs/adr/ops-portal/0028-ops-portal-react-page.md)). The rest is on review.

shadcn/ui's code in `components/ui/` and `lib/utils.ts` is exempt: it stays as its CLI writes it ([ADR-0028 §9](../../docs/adr/ops-portal/0028-ops-portal-react-page.md#9-the-look-and-every-part-come-from-shadcnui)).

## Rules

- **Components and hooks are `function` declarations, never `const X = () =>`.** An arrow function is only for a one-line callback, such as `onClick={() => setOpen(false)}`.
- **No `? :` ternary.** Before the `return`, use `if` with an early `return` for a different screen (`if (orders.loading) { return <Skeleton />; }`), or a named local for a value.
- **In JSX, `{name && <Thing />}` is allowed only when `name` is one plain boolean.** Anything longer becomes a named local first, such as `const showPanel = ...`.
- **One step per line.** Don't chain calls whose results feed each other. Give each step a named local.
- **No `any`.** A reply from the API uses the generated types, never a hand-written copy.
- **Each component's props are one type named `<Component>Props`**, one prop per line.
- **One component per file, named after it** (`OrdersTable.tsx`). A hook's file is its name (`useFilters.ts`).
- **Names:** `PascalCase` for components and types, `camelCase` for everything else. Never `UPPER_CASE`.
- **Plain words** that support staff would use, as in the [root CLAUDE.md](../../CLAUDE.md).

## Comments

- **`/** */` on exported functions and types only**, when the name doesn't explain it. No `//` comments in function bodies.
- **Under 20 words. Link the ADR or doc instead of explaining**, as in the [C# comment rules](comments.md).

## Links

- <https://react.dev/reference/rules>
- <https://react.dev/learn/conditional-rendering>
