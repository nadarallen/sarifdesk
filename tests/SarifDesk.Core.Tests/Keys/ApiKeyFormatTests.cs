using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SarifDesk.Core.Keys;
using Xunit;

namespace SarifDesk.Core.Tests.Keys;

public sealed partial class ApiKeyFormatTests
{
    [GeneratedRegex("^sdk_[a-z2-7]{8}_[A-Za-z0-9_-]{43}$")]
    private static partial Regex KeyPattern();

    [Fact]
    public void Generate_Format_MatchesPattern()
    {
        var (fullKey, keyId, secretHash) = ApiKeyFormat.Generate();

        Assert.Matches(KeyPattern(), fullKey);
        Assert.Equal(8, keyId.Length);
        Assert.Equal(32, secretHash.Length);
        Assert.StartsWith($"sdk_{keyId}_", fullKey, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_TwoKeys_Differ()
    {
        var first = ApiKeyFormat.Generate();
        var second = ApiKeyFormat.Generate();

        Assert.NotEqual(first.FullKey, second.FullKey);
        Assert.NotEqual(first.SecretHash, second.SecretHash);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tok_abcdefgh_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("SDK_abcdefgh_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("sdk_abc1efgh_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("sdk_ABCDEFGH_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void TryParse_WrongPrefix_False(string? candidate)
    {
        var ok = ApiKeyFormat.TryParse(candidate, out var keyId, out var hash);

        Assert.False(ok);
        Assert.Empty(keyId);
        Assert.Empty(hash);
    }

    [Theory]
    [InlineData("sdk_abcdefgh_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA!")]
    [InlineData("sdk_abcdefgh_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("sdk_abcdefgh_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+AA")]
    [InlineData("sdk_abcdefgh_short")]
    public void TryParse_BadBase64_False(string candidate)
    {
        var ok = ApiKeyFormat.TryParse(candidate, out var keyId, out var hash);

        Assert.False(ok);
        Assert.Empty(keyId);
        Assert.Empty(hash);
    }

    [Fact]
    public void TryParse_ValidKey_ReturnsHashOfSecret()
    {
        var (fullKey, expectedKeyId, expectedHash) = ApiKeyFormat.Generate();
        var secretPart = fullKey[("sdk_".Length + expectedKeyId.Length + 1)..];
        var rawSecretHash = SHA256.HashData(Base64Url.DecodeFromChars(secretPart));

        var ok = ApiKeyFormat.TryParse(fullKey, out var parsedKeyId, out var parsedHash);

        Assert.True(ok);
        Assert.Equal(expectedKeyId, parsedKeyId);
        Assert.Equal(expectedHash, parsedHash);
        Assert.Equal(rawSecretHash, parsedHash);
        Assert.True(ApiKeyFormat.Verify(expectedHash, parsedHash));
    }

    [Fact]
    public void Verify_DifferentLength_False()
    {
        var stored = new byte[32];
        var shorter = new byte[16];

        Assert.False(ApiKeyFormat.Verify(stored, shorter));
    }

    [Fact]
    public void Verify_EmptyHashes_False()
    {
        Assert.False(ApiKeyFormat.Verify([], []));
    }

    [Fact]
    public void Verify_MatchingAndMismatchedHashes_ReturnExpected()
    {
        var (_, _, hash1) = ApiKeyFormat.Generate();
        var (_, _, hash2) = ApiKeyFormat.Generate();

        Assert.True(ApiKeyFormat.Verify(hash1, hash1.ToArray()));
        Assert.False(ApiKeyFormat.Verify(hash1, hash2));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ingest,")]
    [InlineData("admin")]
    [InlineData("read,write")]
    public void Scope_Parse_UnknownScope_Throws(string? input)
    {
        Assert.Throws<ArgumentException>(() => KeyScopeExtensions.Parse(input));
    }

    [Fact]
    public void Scope_Parse_ValidCombinedScopes_Succeeds()
    {
        var scope = KeyScopeExtensions.Parse("ingest, read");

        Assert.Equal(KeyScope.Ingest | KeyScope.Read, scope);
        Assert.True(scope.HasRead());
    }

    [Fact]
    public void Scope_TriageImpliesRead()
    {
        var triage = KeyScopeExtensions.Parse("triage");
        var ingestOnly = KeyScopeExtensions.Parse("ingest");

        Assert.True(triage.HasRead());
        Assert.False(ingestOnly.HasRead());
        Assert.False(KeyScope.None.HasRead());
    }
}
