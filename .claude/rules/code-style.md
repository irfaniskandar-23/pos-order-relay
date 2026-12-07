---
paths:
  - "**/*.cs"
---

# Code style

A method reads as a list of steps. A reader never has to unpick nested or packed code to see what it does.

## Rules

- **Methods and local functions use a `{ }` block body, never `=>`.** `.editorconfig` makes this a build error (IDE0022, IDE0061).
- **No `? :` ternary.** Use `if`/`else`. `.editorconfig` stops the IDE suggesting ternaries (IDE0045, IDE0046), but the build can't forbid them.
- **One step per line.** Don't chain calls whose results feed each other on one line. Give each step a named local. A LINQ query puts each call on its own line.
- **A lambda longer than one line becomes a named private method**, passed by name.
- **No packed syntax that hides a step**: no `??=` or `?? throw` inside another expression, no `is { } x` patterns, no tuple tricks. A plain `if` is fine.
- **Every property or record parameter goes on its own line**, its attributes on the lines above it, with an empty line between properties:

  ```csharp
  public sealed record TokenResponseDto(
      [property: JsonPropertyName("access_token")]
      string AccessToken,

      [property: JsonPropertyName("expires_in")]
      int ExpiresIn
  );
  ```

- **A type that crosses the wire ends in `Dto`**: an HTTP request or response body, or a queue message, for example `TokenRequestDto`. A type that only lives inside the app keeps a plain name, for example `TokenRequest` in `Core/`.
- **Constants use PascalCase**, never UPPER_CASE.
- A string that names something outside the method (a claim name, a header, a setting) becomes a `private const` at the top of the class. Log messages and error text stay inline.

These rules apply however a file is changed, not only through the editor.

## Links

- <https://learn.microsoft.com/dotnet/fundamentals/code-analysis/style-rules/ide0022>
- <https://learn.microsoft.com/dotnet/fundamentals/code-analysis/style-rules/ide0045>
- <https://learn.microsoft.com/dotnet/csharp/fundamentals/coding-style/identifier-names#naming-conventions>
