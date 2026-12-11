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

    [Fact]
    public async Task AddHttpRecorder_TwoClientsFromFactory_ShareOneCassette()
    {
        const string cassetteName = "AddHttpRecorder_TwoClientsFromFactory_ShareOneCassette";
        var primary = new CountingHandler();
        var services = new ServiceCollection();
        services.AddSingleton(_ => new HttpRecorderRegistry(() => primary));
        services.AddHttpRecorderStore<InMemoryCassetteStore>();
        services.AddHttpClient("first").AddHttpRecorder(cassetteName, o => o.Mode = RecordMode.Once);
        services.AddHttpClient("second").AddHttpRecorder(cassetteName, o => o.Mode = RecordMode.Once);

        await using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        using var first = factory.CreateClient("first");
        using var second = factory.CreateClient("second");
        using var firstResponse = await first.GetAsync(UserUri);
        using var secondResponse = await second.GetAsync(UserUri);

        Assert.Equal(1, primary.Calls);
    }

    [Fact]
    public async Task AddHttpRecorder_DisposeProviderAsync_FlushesCassette()
    {
        const string cassetteName = "AddHttpRecorder_DisposeProviderAsync_FlushesCassette";
        var store = new InMemoryCassetteStore();
        var services = new ServiceCollection();
        services.AddSingleton(_ => new HttpRecorderRegistry(() => new CountingHandler()));
        services.AddSingleton<ICassetteStore>(store);
        services.AddHttpClient("recorded").AddHttpRecorder(cassetteName, o => o.Mode = RecordMode.Once);

        var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("recorded");
        using var response = await client.GetAsync(UserUri);

        await provider.DisposeAsync();

        Assert.True(store.Contains(cassetteName));
    }

    /// <summary>
    /// Stands in for the primary handler and counts how many requests reach it.
    /// </summary>
    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":1}"),
            });
        }
    }
}
