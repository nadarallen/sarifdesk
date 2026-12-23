using SarifDesk.Core.Text;
using Xunit;

namespace SarifDesk.Core.Tests.Text;

public sealed class SanitizerTests
{
    [Fact]
    public void Clean_AnsiEscape_Removed()
    {
        var cleaned = Sanitizer.Clean("Alert \u001b[31mRED\u001b[0m text\u007f\u0085", 100);

        Assert.DoesNotContain("\u001b", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("\u007f", cleaned, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0085", cleaned, StringComparison.Ordinal);
        Assert.Equal("Alert [31mRED[0m text", cleaned);
    }

    [Fact]
    public void Clean_BidiOverride_Removed()
    {
        var cleaned = Sanitizer.Clean("a\u202eb\u202cc\u2066d\u2069e\u200ef\u200fg\u061Ch", 100);

        Assert.Equal("abcdefgh", cleaned);
    }

    [Fact]
    public void Clean_EmojiAtBoundary_NotSplit()
    {
        // "ab😀cd" has length 6 (emoji occupies UTF-16 indices 2..3).
        // With maxChars = 4, budget before ellipsis is 3, so "😀" cannot fit and must not be split.
        var cleaned = Sanitizer.Clean("ab😀cd", 4);

        Assert.Equal("ab\u2026", cleaned);
        Assert.Equal(3, cleaned.Length);
        Assert.False(char.IsHighSurrogate(cleaned[1]));
    }

    [Fact]
    public void Clean_LongInput_TruncatedWithEllipsis()
    {
        var cleaned = Sanitizer.Clean("abcdefghij", 5);

        Assert.Equal("abcd\u2026", cleaned);
        Assert.Equal(5, cleaned.Length);
    }

    [Fact]
    public void Clean_Null_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, Sanitizer.Clean(null, 50));
        Assert.Null(Sanitizer.CleanOrNull(null, 50));
    }

    [Fact]
    public void Clean_NewlinesAndTabs_Kept()
    {
        var cleaned = Sanitizer.Clean("line1\r\n\tline2\n\rline3\0", 100);

        Assert.Equal("line1\n\tline2\nline3", cleaned);
    }

    [Fact]
    public void Clean_ZeroOrNegativeMaxChars_Handled()
    {
        Assert.Equal(string.Empty, Sanitizer.Clean("abc", 0));
        Assert.Equal("\u2026", Sanitizer.Clean("abc", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Sanitizer.Clean("abc", -1));
    }

    [Fact]
    public void Clean_OversizedFirstElement_KeepsContent()
    {
        var first = Sanitizer.Clean("a" + new string('\u0301', 2000), 10);
        var second = Sanitizer.Clean("b" + new string('\u0301', 2000), 10);

        Assert.True(first.Length > 1);
        Assert.Equal(10, first.Length);
        Assert.EndsWith("\u2026", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Clean_OversizedFirstElementWithSurrogatePair_DoesNotSplitSurrogate()
    {
        // Family emoji is a single text element of length 8; maxChars=5 (budget 4) lands inside the second surrogate pair.
        var family = Sanitizer.Clean("👨\u200D👩\u200D👧", 5);
        Assert.Equal("👨\u200D\u2026", family);
        Assert.False(char.IsHighSurrogate(family[^2]));

        // Surrogate pair (length 2) followed by more text with maxChars=2 (budget 1) backs off to ellipsis only rather than splitting.
        Assert.Equal("\u2026", Sanitizer.Clean("😀x", 2));
    }

    [Fact]
    public void Clean_OversizedSecondElement_FillsTheBudget()
    {
        var cleaned = Sanitizer.Clean("xa" + new string('\u0301', 2000), 10);

        Assert.Equal(10, cleaned.Length);
        Assert.StartsWith("xa\u0301", cleaned, StringComparison.Ordinal);
    }
}
