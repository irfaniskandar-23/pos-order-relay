---
paths:
  - "**/*.cs"
  - "**/*.csproj"
---

# Comments

The code says what it does. A comment says only what the code can't: why it exists, when that isn't obvious.

## Rules

- **C#: XML doc comments (`///`) on types and members only.** No `//` comments anywhere: not inside method bodies, not trailing a line, not in `Program.cs`.
- **Comment only what isn't obvious.** A name that explains itself needs no `<summary>`.
- **Say what the code is for, never what it does line by line.**
- **Under 20 words per member**, counting every tag together, not counting `<see href>` links.
- **When the code follows a documented practice, link the page** with `<see href="..."/>` instead of explaining it. Never quote the docs.
- **Link the ADR that decided it** by its number and section, for example `(ADR-0022 §1)`. The reasoning lives in the ADR, not in the comment.
- **Every `Add...` or `Use...` extension method gets a one-line `<summary>`**, because that's what hovering the call in `Program.cs` shows.
- `.csproj` files: `<!-- -->` comments follow the same length and purpose rules.

## Example

Good:

```csharp
/// <summary>Grab's OAuth: issuing tokens and checking them (ADR-0022 §1).</summary>
public static IHostApplicationBuilder AddOAuth(this IHostApplicationBuilder builder)
```

Bad:

```csharp
// loop over the clients and add each one to the list
foreach (OAuthClient client in clients) list.Add(client);
```

## Links

- <https://learn.microsoft.com/dotnet/csharp/language-reference/xmldoc/recommended-tags>
- <https://learn.microsoft.com/dotnet/csharp/misc/cs1587>
