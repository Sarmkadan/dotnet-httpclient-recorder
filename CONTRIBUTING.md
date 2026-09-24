# Contributing

## Build and test

```bash
dotnet build
dotnet test
```

Requires .NET 8 SDK. Warnings are errors; the build must be clean.

## Pull requests

1. Branch from `main`.
2. Keep changes focused - one feature or fix per PR.
3. Add or update tests in `tests/dotnet-httpclient-recorder.Tests`.
4. Follow `.editorconfig` (file-scoped namespaces, braces always, 4 spaces).
5. Public API needs XML doc comments.
6. Commit messages: Conventional Commits (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`).

## Reporting issues

Include the .NET version, a minimal repro, and the cassette file if relevant (redact secrets first).
