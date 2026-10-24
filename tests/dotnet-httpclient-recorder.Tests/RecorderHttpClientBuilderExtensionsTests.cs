using HttpClientRecorder.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace HttpClientRecorder.Tests;

public class RecorderHttpClientBuilderExtensionsTests
{
    private const string UserUri = "https://api.example.com/users/1";

    [Fact]
    public void AddHttpRecorder_ResolvesClientWithRecordingHandler()
    {
        var services = new ServiceCollection();
        services.AddHttpClient("recorded")
            .AddHttpRecorder("AddHttpRecorder_ResolvesClient", o => o.Mode = RecordMode.Replay);

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        var exception = Record.Exception(() => factory.CreateClient("recorded"));

        Assert.Null(exception);
    }

    [Fact]
    public async Task AddHttpRecorder_UsesRegisteredStore()
    {
        var services = new ServiceCollection();
        services.AddHttpRecorderStore<InMemoryCassetteStore>();
        services.AddHttpClient("replayed")
            .AddHttpRecorder("AddHttpRecorder_UsesRegisteredStore", o => o.Mode = RecordMode.Replay);

        using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<ICassetteStore>();
        var cassette = new Cassette("AddHttpRecorder_UsesRegisteredStore");
        cassette.Add(new RecordedInteraction(
            new RecordedRequest("GET", UserUri, new Dictionary<string, string[]>(), null),
            new RecordedResponse(200, new Dictionary<string, string[]>(), "{\"id\":1}"),
            DateTimeOffset.UnixEpoch));
        await store.SaveAsync(cassette);

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("replayed");
        using var response = await client.GetAsync(UserUri);

        Assert.Equal("{\"id\":1}", await response.Content.ReadAsStringAsync());
    }
}
