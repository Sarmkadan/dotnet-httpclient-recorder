using System.Net;
using System.Net.Http.Headers;
using System.Text;
using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class HttpMessageSnapshotTests
{
    private const string JsonBody = "{\"name\":\"widget\"}";

    [Fact]
    public async Task FromRequestAsync_CapturesMethodUriAndBody()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/api/items")
        {
            Content = new StringContent(JsonBody, Encoding.UTF8, "application/json"),
        };

        var snapshot = await HttpMessageSnapshot.FromRequestAsync(request, new RecorderOptions());

        Assert.Equal("POST", snapshot.Method);
        Assert.Equal("https://example.test/api/items", snapshot.Uri);
        Assert.Equal(JsonBody, snapshot.Body);
    }

    [Fact]
    public async Task FromRequestAsync_RedactsAuthorizationHeader()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/items");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret-token");

        var snapshot = await HttpMessageSnapshot.FromRequestAsync(request, new RecorderOptions());

        Assert.False(snapshot.Headers.ContainsKey("Authorization"));
    }

    [Fact]
    public async Task FromRequestAsync_CustomRedactedHeader_IsRemoved()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/items");
        request.Headers.TryAddWithoutValidation("X-Api-Key", "key-value");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        var options = new RecorderOptions();
        options.RedactedRequestHeaders.Add("X-Api-Key");

        var snapshot = await HttpMessageSnapshot.FromRequestAsync(request, options);

        Assert.False(snapshot.Headers.ContainsKey("X-Api-Key"));
        Assert.Equal(["application/json"], snapshot.Headers["Accept"]);
    }

    [Fact]
    public async Task FromRequestAsync_IncludesContentTypeFromContentHeaders()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/api/items")
        {
            Content = new StringContent(JsonBody, Encoding.UTF8, "application/json"),
        };

        var snapshot = await HttpMessageSnapshot.FromRequestAsync(request, new RecorderOptions());

        Assert.Equal(["application/json; charset=utf-8"], snapshot.Headers["Content-Type"]);
    }

    [Fact]
    public async Task FromRequestAsync_BodyStillReadableAfterSnapshot()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/api/items")
        {
            Content = new StringContent(JsonBody, Encoding.UTF8, "application/json"),
        };

        var snapshot = await HttpMessageSnapshot.FromRequestAsync(request, new RecorderOptions());
        var body = await request.Content!.ReadAsStringAsync();

        Assert.Equal(snapshot.Body, body);
        Assert.Equal(JsonBody, body);
    }

    [Fact]
    public async Task FromRequestAsync_NoContent_BodyIsNull()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/items");

        var snapshot = await HttpMessageSnapshot.FromRequestAsync(request, new RecorderOptions());

        Assert.Null(snapshot.Body);
    }

    [Fact]
    public async Task FromResponseAsync_RedactsSetCookieByDefault()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("ok"),
        };
        response.Headers.TryAddWithoutValidation("Set-Cookie", "session=secret");
        response.Headers.TryAddWithoutValidation("X-Request-Id", "abc");

        var snapshot = await HttpMessageSnapshot.FromResponseAsync(response, new RecorderOptions());

        Assert.False(snapshot.Headers.ContainsKey("Set-Cookie"));
        Assert.Equal(["abc"], snapshot.Headers["X-Request-Id"]);
    }

    [Fact]
    public async Task FromResponseAsync_CapturesStatusCodeAndBody()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent(JsonBody, Encoding.UTF8, "application/json"),
        };

        var snapshot = await HttpMessageSnapshot.FromResponseAsync(response, new RecorderOptions());

        Assert.Equal(201, snapshot.StatusCode);
        Assert.Equal(JsonBody, snapshot.Body);
    }

    [Fact]
    public async Task FromResponseAsync_PngBytes_StoresBase64()
    {
        byte[] bytes = [0x89, 0x50, 0x4E, 0x47, 0xFF, 0x00];
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        var snapshot = await HttpMessageSnapshot.FromResponseAsync(response, new RecorderOptions());

        Assert.Equal("base64", snapshot.BodyEncoding);
        Assert.Equal("iVBOR/8A", snapshot.Body);
    }

    [Fact]
    public async Task FromResponseAsync_JsonUtf8_StoresText()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"a\":\"ü\"}", Encoding.UTF8, "application/json"),
        };

        var snapshot = await HttpMessageSnapshot.FromResponseAsync(response, new RecorderOptions());

        Assert.Null(snapshot.BodyEncoding);
        Assert.Equal("{\"a\":\"ü\"}", snapshot.Body);
    }

    [Fact]
    public async Task ToResponseMessage_Base64Body_RestoresExactBytes()
    {
        byte[] bytes = [0x89, 0x50, 0x4E, 0x47, 0xFF, 0x00];
        var recorded = new RecordedResponse(
            200,
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Content-Type"] = ["image/png"],
            },
            "iVBOR/8A")
        {
            BodyEncoding = "base64",
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/image");

        using var response = HttpMessageSnapshot.ToResponseMessage(recorded, request);

        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public void ToResponseMessage_404_ReasonPhraseIsNotFoundWithSpace()
    {
        var recorded = new RecordedResponse(404, new Dictionary<string, string[]>(), null);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/missing");

        using var response = HttpMessageSnapshot.ToResponseMessage(recorded, request);

        Assert.Equal("Not Found", response.ReasonPhrase);
    }

    [Fact]
    public async Task ToResponseMessage_RestoresStatusHeadersAndBody()
    {
        const string body = "{\"error\":\"not found\"}";
        var recorded = new RecordedResponse(
            404,
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["X-Request-Id"] = ["req-1"],
                ["Content-Type"] = ["application/json"],
            },
            body);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/missing");

        using var response = HttpMessageSnapshot.ToResponseMessage(recorded, request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(["req-1"], response.Headers.GetValues("X-Request-Id"));
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public void ToResponseMessage_SetsRequestMessage()
    {
        var recorded = new RecordedResponse(200, new Dictionary<string, string[]>(), null);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/api/items");

        using var response = HttpMessageSnapshot.ToResponseMessage(recorded, request);

        Assert.Same(request, response.RequestMessage);
    }
}
