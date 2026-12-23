using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;

namespace SarifDesk.Core.Keys;

/// <summary>
/// Generates, parses, and constant-time verifies <c>sdk_&lt;keyId&gt;_&lt;secret&gt;</c> API keys (SEC-007).
/// </summary>
public static class ApiKeyFormat
{
    private const string Prefix = "sdk_";
    private const string KeyIdAlphabet = "abcdefghijklmnopqrstuvwxyz234567";
    private const int KeyIdLength = 8;
    private const int SecretByteCount = 32;
    private const int SecretBase64UrlLength = 43;
    private const int ExpectedKeyLength = 4 + KeyIdLength + 1 + SecretBase64UrlLength;

    /// <summary>
    /// Generates a new API key, its 8-character lookup identifier, and the SHA-256 hash of its secret.
    /// </summary>
    public static (string FullKey, string KeyId, byte[] SecretHash) Generate()
    {
        var keyId = RandomNumberGenerator.GetString(KeyIdAlphabet, KeyIdLength);
        Span<byte> secretBytes = stackalloc byte[SecretByteCount];
        RandomNumberGenerator.Fill(secretBytes);

        var secret = Base64Url.EncodeToString(secretBytes);
        var secretHash = SHA256.HashData(secretBytes);

        return ($"{Prefix}{keyId}_{secret}", keyId, secretHash);
    }

    /// <summary>
    /// Validates the <c>sdk_&lt;keyId&gt;_&lt;secret&gt;</c> format and extracts the key ID and secret SHA-256 hash.
    /// </summary>
    public static bool TryParse(string? presented, out string keyId, out byte[] secretHash)
    {
        keyId = string.Empty;
        secretHash = [];

        if (presented is null || presented.Length != ExpectedKeyLength)
        {
            return false;
        }

        if (!presented.StartsWith(Prefix, StringComparison.Ordinal) || presented[Prefix.Length + KeyIdLength] != '_')
        {
            return false;
        }

        var keyIdSpan = presented.AsSpan(Prefix.Length, KeyIdLength);
        foreach (var ch in keyIdSpan)
        {
            if (ch is not ((>= 'a' and <= 'z') or (>= '2' and <= '7')))
            {
                return false;
            }
        }

        var secretSpan = presented.AsSpan(Prefix.Length + KeyIdLength + 1);
        Span<byte> secretBytes = stackalloc byte[SecretByteCount];
        if (Base64Url.DecodeFromChars(secretSpan, secretBytes, out _, out var bytesWritten) != OperationStatus.Done
            || bytesWritten != SecretByteCount)
        {
            return false;
        }

        keyId = keyIdSpan.ToString();
        secretHash = SHA256.HashData(secretBytes);
        return true;
    }

    /// <summary>
    /// Compares a stored secret hash against a presented secret hash in constant time.
    /// </summary>
    public static bool Verify(byte[] storedHash, byte[] presentedHash)
    {
        ArgumentNullException.ThrowIfNull(storedHash);
        ArgumentNullException.ThrowIfNull(presentedHash);

        return storedHash.Length == SecretByteCount
            && CryptographicOperations.FixedTimeEquals(storedHash, presentedHash);
    }
}
