# dotnet-httpclient-recorder

Record/replay HTTP interactions for .NET integration tests (VCR-style).

## Commands

```bash
dotnet build                 # build all
dotnet test                  # run xunit tests
dotnet pack src/dotnet-httpclient-recorder -c Release   # produce NuGet package
```

## Layout

- `src/dotnet-httpclient-recorder/` - library, namespace `HttpClientRecorder`, assembly `HttpClientRecorder`
- `tests/dotnet-httpclient-recorder.Tests/` - xunit tests

## Architecture

- `RecordingHandler` - `DelegatingHandler`; entry point. Intercepts `SendAsync`, consults cassette per `RecordMode`.
- `RecorderOptions` - mode, cassette dir, redaction, matching config.
- `ICassette` / `ICassetteStore` - in-memory interaction list and its persistence (default: JSON files).
- `IRequestMatcher` - strategy for matching live request to recorded one.
- `RecordedInteraction` / `RecordedRequest` / `RecordedResponse` - immutable serializable records.
- `CassetteMissException` - thrown in `Replay` mode on no match.

## Conventions

- File-scoped namespaces, 4-space indent, braces always (see `.editorconfig`)
- `Nullable` enabled, `TreatWarningsAsErrors` on, XML docs required on all public members
- No external dependencies in the library beyond BCL (System.Text.Json for serialization)
- Tests: one class per SUT, `Method_Scenario_Expectation` naming
