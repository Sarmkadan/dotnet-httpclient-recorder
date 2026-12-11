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

## Record modes

Set `RecorderOptions.Mode` to choose how the handler treats each request.

| Mode | Network call? | Writes cassette? | On miss |
|------|---------------|------------------|---------|
| `RecordMode.Once` | Only on miss | Yes, if a miss was recorded (on `FlushAsync`) | Makes the real request and records it |
| `RecordMode.Record` | Always | Yes, overwrites the cassette (on `FlushAsync`) | n/a - every request is real |
| `RecordMode.Replay` | Never | No | Throws `CassetteMissException` |
| `RecordMode.Passthrough` | Always | No | n/a - cassette is bypassed |

To make CI fail on any missing recording instead of hitting the network, pick the mode from an environment variable:

```csharp
var options = new RecorderOptions
{
    Mode = Environment.GetEnvironmentVariable("CI") is null ? RecordMode.Once : RecordMode.Replay,
};
```

## Request matching

By default a request matches a recording on method, URI and body. Adjust this with `RecorderOptions`:

```csharp
var options = new RecorderOptions
{
    MatchOnBody = false,
    ConsumeInteractions = true,
};
options.MatchOnHeaders.Add("Accept");
```

- `MatchOnBody = false` - useful when the body holds values that change between runs (timestamps, generated IDs), so the request still matches its recording.
- `MatchOnHeaders.Add("Accept")` - useful when a header selects the response, such as content negotiation between JSON and XML.
- `ConsumeInteractions = true` - useful when the same request is made several times and each call should get the next recording, such as polling a job status endpoint.

For rules the options cannot express, implement `IRequestMatcher` and assign it to `Matcher`. The example below ignores the query string:

```csharp
using HttpClientRecorder;

public sealed class IgnoreQueryMatcher : IRequestMatcher
{
    public bool Matches(RecordedRequest live, RecordedRequest recorded) =>
        string.Equals(live.Method, recorded.Method, StringComparison.OrdinalIgnoreCase)
        && string.Equals(StripQuery(live.Uri), StripQuery(recorded.Uri), StringComparison.Ordinal);

    private static string StripQuery(string uri)
    {
        var index = uri.IndexOf('?', StringComparison.Ordinal);
        return index < 0 ? uri : uri[..index];
    }
}

var options = new RecorderOptions
{
    Matcher = new IgnoreQueryMatcher(),
};
```

When `Matcher` is set, it replaces the default matcher, so `MatchOnBody` and `MatchOnHeaders` no longer apply. Setting `MatchOnHeaders` together with `Matcher` is rejected: `RecordingHandler` throws `ArgumentException` at construction. To combine both, compose `DefaultRequestMatcher` with your matcher using `CompositeRequestMatcher`.

## Redaction

Secrets are stripped from requests and responses before they reach a cassette. The defaults are:

- Request headers: `Authorization`, `Cookie` (`RedactedRequestHeaders`)
- Response headers: `Set-Cookie` (`RedactedResponseHeaders`)

Header names are matched case-insensitively. Add your own request headers like this:

```csharp
var options = new RecorderOptions();
options.RedactedRequestHeaders.Add("X-Api-Key");
```

By default redacted headers are removed. Set `RedactionStyle = RedactionStyle.Mask` to keep them with the value `[REDACTED]` instead.

## Cassette files

`FileCassetteStore` (the default store) writes one `{name}.json` file per cassette into `RecorderOptions.CassetteDirectory`. The file uses indented JSON with camelCase keys:

```json
{
  "version": 1,
  "name": "GitHubApi_GetsUser",
  "interactions": [
    {
      "request": {
        "method": "GET",
        "uri": "https://api.github.com/users/octocat",
        "headers": {
          "Accept": [
            "application/vnd.github+json"
          ]
        },
        "body": null
      },
      "response": {
        "statusCode": 200,
        "headers": {
          "Content-Type": [
            "application/json; charset=utf-8"
          ]
        },
        "body": "{\"login\":\"octocat\",\"id\":583231,\"type\":\"User\",\"name\":\"The Octocat\"}"
      },
      "recordedAt": "2026-10-24T09:15:02.418+00:00"
    }
  ]
}
```

- `version` is the file format version. The current value is `1`.
- `name` is the cassette name passed to `RecordingHandler`. The file name is a sanitized copy of it. Names are sanitized identically on all OSes, so a cassette recorded on Windows is found on Linux and macOS and the reverse. Characters invalid on any OS (control characters, `"*/:<>?\|`) and spaces become `_`, trailing `.` and `_` are removed, Windows device names such as `CON` get a `_` suffix, and names longer than 150 characters are truncated and suffixed with a short hash.
- Every header maps to an array of values, since a header can repeat.
- `body` is the body as text, or `null` when there is none.
- `recordedAt` is the UTC time the interaction was captured.

Cassettes are safe to commit because redacted headers are never written. By default `Authorization` and `Cookie` are removed from requests and `Set-Cookie` is removed from responses, and with `RedactionStyle.Mask` only the `[REDACTED]` placeholder is stored, never the secret. Redaction covers only the headers you list, so check the bodies and any custom headers before committing.

## Custom storage

Cassettes are persisted through `ICassetteStore`, which has two methods:

- `Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default)` returns the cassette with that name, or an empty one if none exists.
- `Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)` persists the cassette, replacing any earlier copy with the same name.

The example below keeps cassettes in an in-memory dictionary:

```csharp
using HttpClientRecorder;

public sealed class DictionaryCassetteStore : ICassetteStore
{
    private readonly Dictionary<string, List<RecordedInteraction>> _cassettes = new(StringComparer.Ordinal);

    public Task<ICassette> LoadAsync(string name, CancellationToken cancellationToken = default)
    {
        var interactions = _cassettes.TryGetValue(name, out var stored)
            ? stored
            : new List<RecordedInteraction>();

        return Task.FromResult<ICassette>(new Cassette(name, interactions));
    }

    public Task SaveAsync(ICassette cassette, CancellationToken cancellationToken = default)
    {
        _cassettes[cassette.Name] = cassette.Interactions.ToList();

        return Task.CompletedTask;
    }
}
```

Pass the store to the three-argument constructor. When a store is given, `RecorderOptions.CassetteDirectory` is not used:

```csharp
var store = new DictionaryCassetteStore();
var handler = new RecordingHandler("GitHubApi_GetsUser", new RecorderOptions(), store);
```

`Cassette` is the library's own `ICassette` implementation, so the store can build one from a list of interactions. `InMemoryCassetteStore` in the library does the same job and is a ready-made option for tests.

## Usage with IHttpClientFactory

Register the handler on a named client with `AddHttpMessageHandler`:

```csharp
var options = new RecorderOptions
{
    Mode = RecordMode.Once,
    CassetteDirectory = "cassettes",
};

services.AddHttpClient("github")
    .AddHttpMessageHandler(() => new RecordingHandler("GitHub", options));
```

The factory creates the handler itself, so the test has no reference to call `FlushAsync` on. Create the handler yourself and return that instance from the lambda to keep the reference:

```csharp
var handler = new RecordingHandler("GitHub", new RecorderOptions());

services.AddHttpClient("github")
    .AddHttpMessageHandler(() => handler);
```

`FlushAsync` must be awaited at the end of the test. It writes the cassette only when a miss was recorded, so a test that skips the flush silently saves nothing. `DisposeAsync` flushes too and reports save failures, so a test that creates its own handler can use `await using`:

```csharp
await using var handler = new RecordingHandler("GitHub", new RecorderOptions());
```

With xUnit, dispose the handler in `IAsyncLifetime.DisposeAsync`:

```csharp
public sealed class GitHubApiTests : IAsyncLifetime
{
    private readonly RecordingHandler _handler = new("GitHub", new RecorderOptions());

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _handler.DisposeAsync().AsTask();
}
```

## Dependency injection package

`HttpClientRecorder.DependencyInjection` attaches recording to named `IHttpClientBuilder` registrations. Each cassette name gets one recorder, shared by every client that uses it, so the cassette is loaded and saved once even though `IHttpClientFactory` rebuilds handler chains over time:

```csharp
using HttpClientRecorder;
using HttpClientRecorder.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHttpClient("github")
    .AddHttpRecorder("GitHubApi_GetsUser", o => o.Mode = RecordMode.Once);

await using var provider = services.BuildServiceProvider();
var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("github");
var response = await client.GetAsync("https://api.github.com/users/octocat");

await provider.GetRequiredService<HttpRecorderRegistry>().FlushAllAsync(); // saves cassettes with new recordings
```

- `FlushAllAsync` saves every cassette with unsaved interactions and throws `AggregateException` if any save fails. Disposing the service provider also saves them.
- The primary handler configured on the named client (for example with `ConfigurePrimaryHttpMessageHandler`) is bypassed when recording through DI. Requests go to the `HttpClientHandler` that `HttpRecorderRegistry` creates, or to the handler you pass to its constructor.
- The `configure` callback applies only to the first client that uses a cassette name. Later clients with the same name reuse that recorder.

## Installation

```bash
dotnet add package HttpClientRecorder
```

## Status

Core record/replay logic is implemented: `RecordingHandler`, the file and in-memory cassette stores, and the default request matcher. The public API may still change before 1.0.

## License

MIT - see [LICENSE](LICENSE).
