using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class RecorderOptionsValidatorTests
{
    [Fact]
    public void Validate_Defaults_Passes()
    {
        var exception = Record.Exception(() => RecorderOptionsValidator.Validate(new RecorderOptions()));

        Assert.Null(exception);
    }

    [Fact]
    public void GetErrors_EmptyCassetteDirectory_ReportsError()
    {
        var options = new RecorderOptions { CassetteDirectory = "" };

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Contains(errors, error => error.Contains("CassetteDirectory", StringComparison.Ordinal));
    }

    [Fact]
    public void GetErrors_HeaderBothMatchedAndRedacted_ReportsHeaderName()
    {
        var options = new RecorderOptions();
        options.MatchOnHeaders.Add("Cookie");

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Contains(errors, error => error.Contains("'Cookie'", StringComparison.Ordinal));
    }

    [Fact]
    public void GetErrors_CustomMatcherWithMatchOnHeaders_ReportsError()
    {
        var options = new RecorderOptions { Matcher = new DelegateRequestMatcher((live, recorded) => true) };
        options.MatchOnHeaders.Add("X-B");
        options.MatchOnHeaders.Add("Accept");

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Contains(errors, error => error.Contains("Accept, X-B", StringComparison.Ordinal));
    }

    [Fact]
    public void GetErrors_CustomMatcherWithoutMatchOnHeaders_NoErrors()
    {
        var options = new RecorderOptions { Matcher = new DelegateRequestMatcher((live, recorded) => true) };

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Empty(errors);
    }

    [Fact]
    public void GetErrors_CustomMatcherAndMatchOnBodyFalse_NoErrors()
    {
        var options = new RecorderOptions
        {
            Matcher = new DelegateRequestMatcher((live, recorded) => true),
            MatchOnBody = false,
        };

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Empty(errors);
    }

    [Fact]
    public void GetErrors_CassetteDirectoryWithNewline_ReportsError()
    {
        var options = new RecorderOptions { CassetteDirectory = "cassettes\n" };

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Contains(errors, error => error.Contains("CassetteDirectory", StringComparison.Ordinal));
    }

    [Fact]
    public void GetErrors_UndefinedMode_ReportsError()
    {
        var options = new RecorderOptions { Mode = (RecordMode)42 };

        var errors = RecorderOptionsValidator.GetErrors(options);

        Assert.Contains(errors, error => error.Contains("Mode", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_MultipleErrors_MessageContainsAll()
    {
        var options = new RecorderOptions { CassetteDirectory = " ", Mode = (RecordMode)42 };
        options.MatchOnHeaders.Add("Authorization");

        var exception = Assert.Throws<ArgumentException>(() => RecorderOptionsValidator.Validate(options));

        Assert.Contains("CassetteDirectory", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'42'", exception.Message, StringComparison.Ordinal);
        Assert.Contains("'Authorization'", exception.Message, StringComparison.Ordinal);
        Assert.Contains(Environment.NewLine, exception.Message, StringComparison.Ordinal);
    }
}
