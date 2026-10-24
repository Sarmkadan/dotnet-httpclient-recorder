using Microsoft.Extensions.DependencyInjection;

namespace HttpClientRecorder.DependencyInjection;

/// <summary>
/// Extension methods that attach <see cref="RecordingHandler"/> to <see cref="IHttpClientBuilder"/> registrations.
/// </summary>
public static class RecorderHttpClientBuilderExtensions
{
    /// <summary>
    /// Adds a <see cref="RecordingHandler"/> to the HTTP client pipeline. The cassette store is resolved from the
    /// service provider when one is registered (see <see cref="AddHttpRecorderStore{TStore}"/>); otherwise a
    /// <see cref="FileCassetteStore"/> over <see cref="RecorderOptions.CassetteDirectory"/> is used.
    /// </summary>
    /// <param name="builder">The HTTP client builder to extend.</param>
    /// <param name="cassetteName">Name of the cassette to record to / replay from.</param>
    /// <param name="configure">Optional callback that configures the <see cref="RecorderOptions"/> for each handler.</param>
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

        return builder.AddHttpMessageHandler(sp =>
        {
            var options = new RecorderOptions();
            configure?.Invoke(options);

            var store = sp.GetService<ICassetteStore>() ?? new FileCassetteStore(options.CassetteDirectory);

            return new RecordingHandler(cassetteName, options, store);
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
