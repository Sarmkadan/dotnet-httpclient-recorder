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
}
