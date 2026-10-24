using HttpClientRecorder;

namespace HttpClientRecorder.Tests;

public class CassetteNameSanitizerTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public void ToFileName_EmptyOrWhitespace_ThrowsArgumentException(string name)
    {
        Assert.Throws<ArgumentException>(() => CassetteNameSanitizer.ToFileName(name));
    }

    [Fact]
    public void ToFileName_Null_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => CassetteNameSanitizer.ToFileName(null!));
    }

    [Fact]
    public void ToFileName_SurroundingWhitespace_IsTrimmed()
    {
        Assert.Equal("GetUser", CassetteNameSanitizer.ToFileName("  GetUser  "));
    }

    [Fact]
    public void ToFileName_InvalidCharsAndSpaces_BecomeSingleUnderscore()
    {
        var invalid = string.Concat(Path.GetInvalidFileNameChars());

        var result = CassetteNameSanitizer.ToFileName($"a b{invalid}c");

        Assert.Equal("a_b_c", result);
    }

    [Fact]
    public void ToFileName_TestNameWithSlashAndColon_IsSafe()
    {
        var result = CassetteNameSanitizer.ToFileName("MyTests/GetUser(id: 5)");

        Assert.DoesNotContain('/', result);
        Assert.DoesNotContain(' ', result);
        Assert.Equal("MyTests_GetUser(id:_5)", result);
    }

    [Fact]
    public void ToFileName_RunsOfUnderscores_CollapseToOne()
    {
        Assert.Equal("a_b", CassetteNameSanitizer.ToFileName("a___b"));
        Assert.Equal("a_b", CassetteNameSanitizer.ToFileName("a / b"));
    }

    [Fact]
    public void ToFileName_NameAtLimit_IsNotTruncated()
    {
        var name = new string('x', 150);

        Assert.Equal(name, CassetteNameSanitizer.ToFileName(name));
    }

    [Fact]
    public void ToFileName_LongName_TruncatesAndAppendsHashSuffix()
    {
        var name = new string('x', 300);

        var result = CassetteNameSanitizer.ToFileName(name);

        Assert.Matches("^x{150}_[0-9a-f]{8}$", result);
    }

    [Fact]
    public void ToFileName_DistinctLongNamesWithSharedPrefix_StayDistinct()
    {
        var prefix = new string('x', 200);

        var first = CassetteNameSanitizer.ToFileName(prefix + "one");
        var second = CassetteNameSanitizer.ToFileName(prefix + "two");

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void ToFileName_SameInput_ReturnsSameResult()
    {
        var name = new string('y', 400);

        Assert.Equal(CassetteNameSanitizer.ToFileName(name), CassetteNameSanitizer.ToFileName(name));
    }
}
