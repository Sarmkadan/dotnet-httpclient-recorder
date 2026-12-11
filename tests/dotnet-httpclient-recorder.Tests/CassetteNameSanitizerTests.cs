using System.Text;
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
        Assert.Equal("MyTests_GetUser(id_5)", result);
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

    [Theory]
    [InlineData("a:b", "a_b")]
    [InlineData("a*b?c", "a_b_c")]
    [InlineData("a<b>|c", "a_b_c")]
    [InlineData("a\\b", "a_b")]
    public void ToFileName_WindowsInvalidChars_ReplacedOnEveryOs(string name, string expected)
    {
        Assert.Equal(expected, CassetteNameSanitizer.ToFileName(name));
    }

    [Theory]
    [InlineData("CON", "CON_")]
    [InlineData("nul", "nul_")]
    [InlineData("Com1", "Com1_")]
    [InlineData("CON.txt", "CON_.txt")]
    [InlineData("CONSOLE", "CONSOLE")]
    public void ToFileName_ReservedDeviceName_Suffixed(string name, string expected)
    {
        Assert.Equal(expected, CassetteNameSanitizer.ToFileName(name));
    }

    [Fact]
    public void ToFileName_TrailingDot_Stripped()
    {
        Assert.Equal("test", CassetteNameSanitizer.ToFileName("test."));
    }

    [Fact]
    public void ToFileName_SurrogatePairAtCutoff_NotSplit()
    {
        var name = new string('a', 149) + "😀" + new string('b', 10);

        var result = CassetteNameSanitizer.ToFileName(name);

        Assert.StartsWith(new string('a', 149) + "_", result);
        Assert.Equal(result, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(result)));
    }
}
