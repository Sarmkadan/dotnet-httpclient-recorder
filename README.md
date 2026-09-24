# dotnet-httpclient-recorder

Record and replay HTTP calls for integration tests - like VCR / go-vcr for .NET.

Plug a `DelegatingHandler` into your `HttpClient`, run the test once against the real API, and every subsequent run replays the saved responses from a cassette file. No network, no flakiness, no rate limits.

## Features

- Drop-in `DelegatingHandler` - works with `HttpClient`, `IHttpClientFactory`, Refit, Flurl, etc.
- Four modes: `Once` (record if missing), `Record`, `Replay`, `Passthrough`
- Human-readable JSON cassettes, safe to commit
- Header redaction (`Authorization`, `Cookie`, `Set-Cookie` by default)
- Pluggable request matching (method, URI, body, selected headers)
- Pluggable storage backend (`ICassetteStore`)

## Quick start

```csharp
using HttpClientRecorder;

var handler = new RecordingHandler("GitHubApi_GetsUser", new RecorderOptions
{
    Mode = RecordMode.Once,
    CassetteDirectory = "cassettes",
})
{
    InnerHandler = new HttpClientHandler(),
};

var client = new HttpClient(handler);
var response = await client.GetAsync("https://api.github.com/users/octocat");

await handler.FlushAsync(); // writes cassettes/GitHubApi_GetsUser.json on first run
```

Second run: same code, zero network calls.

## Installation

```bash
dotnet add package HttpClientRecorder
```

## Status

Early scaffold - public API shape is defined, core logic is not yet implemented.

## License

MIT - see [LICENSE](LICENSE).
