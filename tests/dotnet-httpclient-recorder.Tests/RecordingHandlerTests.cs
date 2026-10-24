using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class RecordingHandlerTests
{
    [Fact]
    public void Constructor_RejectsEmptyCassetteName()
    {
        Assert.Throws<ArgumentException>(() => new RecordingHandler(""));
    }

    [Fact]
    public void Constructor_WithoutStore_UsesFileCassetteStore()
    {
        using var handler = new RecordingHandler("FetchesUser");

        Assert.IsType<FileCassetteStore>(handler.Store);
    }

    [Fact]
    public void Options_DefaultModeIsOnce()
    {
        var options = new RecorderOptions();
        Assert.Equal(RecordMode.Once, options.Mode);
    }

    [Fact]
    public void Options_RedactsAuthorizationByDefault()
    {
        var options = new RecorderOptions();
        Assert.Contains("authorization", options.RedactedRequestHeaders);
    }

    [Fact]
    public void Constructor_NullStore_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordingHandler("FetchesUser", new RecorderOptions(), null!));
    }

    [Fact]
    public void Constructor_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordingHandler("FetchesUser", null!, new InMemoryCassetteStore()));
    }

    [Fact]
    public void Constructor_WhitespaceName_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new RecordingHandler("   ", new RecorderOptions(), new InMemoryCassetteStore()));
        Assert.Throws<ArgumentException>(() => new RecordingHandler("\t"));
    }

    [Fact]
    public async Task FlushAsync_AfterDispose_ThrowsObjectDisposedException()
    {
        var handler = new RecordingHandler("FetchesUser", new RecorderOptions(), new InMemoryCassetteStore());
        handler.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => handler.FlushAsync());
    }
}
