using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HttpClientRecorder.DependencyInjection;

/// <summary>
/// Extension methods that attach <see cref="RecordingHandler"/> to <see cref="IHttpClientBuilder"/> registrations.
/// </summary>
public static class RecorderHttpClientBuilderExtensions
{
    /// <summary>
    /// Adds a recording handler to the HTTP client pipeline. All pipelines that use the same cassette name share one
    /// <see cref="RecordingHandler"/>, held by <see cref="HttpRecorderRegistry"/>, so the cassette is loaded and saved once.
    /// The cassette store is resolved from the service provider when one is registered (see
    /// <see cref="AddHttpRecorderStore{TStore}"/>); otherwise a <see cref="FileCassetteStore"/> over
    /// <see cref="RecorderOptions.CassetteDirectory"/> is used.
    /// </summary>
    /// <remarks>
    /// Save with <see cref="HttpRecorderRegistry.FlushAllAsync"/>, or let disposing the service provider save them.
    /// The primary handler configured on the named client is bypassed.
    /// </remarks>
    /// <param name="builder">The HTTP client builder to extend.</param>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="configure">Optional callback that configures the <see cref="RecorderOptions"/>. It is applied only by the first
    /// pipeline for each cassette name; later pipelines with the same name reuse that configuration.</param>
    /// <returns>The same <paramref name="builder"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="cassetteName"/> is <c>null</c>, empty or whitespace.</exception>
    public static IHttpClientBuilder AddHttpRecorder(
        this IHttpClientBuilder builder,
        string cassetteName,
        Action<RecorderOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(cassetteName);

        builder.Services.TryAddSingleton<HttpRecorderRegistry>();

        return builder.AddHttpMessageHandler(sp =>
        {
            var options = new RecorderOptions();
            configure?.Invoke(options);

            var store = sp.GetService<ICassetteStore>() ?? new FileCassetteStore(options.CassetteDirectory);

            return sp.GetRequiredService<HttpRecorderRegistry>().CreatePipelineHandler(cassetteName, options, store);
        });
    }

    /// <summary>
    /// Registers <typeparamref name="TStore"/> as the singleton <see cref="ICassetteStore"/> used by
    /// <see cref="AddHttpRecorder"/>.
    /// </summary>
    /// <typeparam name="TStore">Store implementation type.</typeparam>
    /// <param name="services">The service collection to add the store to.</param>
    /// <returns>The same <paramref name="services"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <c>null</c>.</exception>
    public static IServiceCollection AddHttpRecorderStore<TStore>(this IServiceCollection services)
        where TStore : class, ICassetteStore
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddSingleton<ICassetteStore, TStore>();
    }
}
