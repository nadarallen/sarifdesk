using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using SarifDesk.Core.Keys;
using SarifDesk.Core.Text;
using SarifDesk.Data;
using SarifDesk.Data.Entities;

namespace SarifDesk.Web.Application;

/// <summary>
/// Creates, lists and revokes API keys (FR-012).
/// </summary>
public sealed class KeyService(SarifDeskDbContext db, TimeProvider time)
{
    /// <summary>Longest accepted key name.</summary>
    public const int MaxNameLength = 100;

    /// <summary>True when the name is non-empty, short and has no control or bidi characters.</summary>
    public static bool IsValidName([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Length <= MaxNameLength
        && !name.Any(char.IsControl)
        && Sanitizer.Clean(name, MaxNameLength) == name;

    /// <summary>
    /// Stores a new key and returns the full secret. This is the only time it exists outside the caller.
    /// </summary>
    public async Task<string> CreateAsync(string name, KeyScope scopes, CancellationToken cancellationToken = default)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException("Invalid key name.", nameof(name));
        }

        var (fullKey, keyId, hash) = ApiKeyFormat.Generate();
        var now = time.GetUtcNow();
        db.ApiKeys.Add(new ApiKey
        {
            Id = Guid.CreateVersion7(now),
            KeyId = keyId,
            Name = name,
            SecretSha256 = hash,
            Scopes = new[] { KeyScope.Ingest, KeyScope.Read, KeyScope.Triage }
                .Where(scope => scopes.HasFlag(scope))
                .Select(scope => scope.ToString().ToLowerInvariant())
                .ToList(),
            CreatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
        return fullKey;
    }

    /// <summary>All keys, oldest first.</summary>
    public Task<List<ApiKey>> ListAsync(CancellationToken cancellationToken = default) =>
        db.ApiKeys.AsNoTracking().OrderBy(k => k.CreatedAt).ThenBy(k => k.KeyId).ToListAsync(cancellationToken);

    /// <summary>Revokes a key; returns false when the key ID is unknown.</summary>
    public async Task<bool> RevokeAsync(string keyId, CancellationToken cancellationToken = default)
    {
        var key = await db.ApiKeys.SingleOrDefaultAsync(k => k.KeyId == keyId, cancellationToken);
        if (key is null)
        {
            return false;
        }

        key.RevokedAt ??= time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    // Compared against when the key ID is unknown, so that path does the same work as a wrong secret.
    private static readonly byte[] DummyHash = new byte[32];
    private static readonly TimeSpan LastUsedThrottle = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Parses, verifies and checks revocation for a raw API key, updating <c>LastUsedAt</c> when stale.
    /// </summary>
    public async Task<ValidatedKey?> ValidateAsync(string? rawKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawKey) || !ApiKeyFormat.TryParse(rawKey.Trim(), out var keyId, out var hash))
        {
            return null;
        }

        var key = await db.ApiKeys.AsNoTracking()
            .SingleOrDefaultAsync(k => k.KeyId == keyId, cancellationToken);
        var matches = ApiKeyFormat.Verify(key?.SecretSha256 ?? DummyHash, hash);
        if (key is null || !matches || key.RevokedAt is not null)
        {
            return null;
        }

        var now = time.GetUtcNow();
        var staleBefore = now - LastUsedThrottle;
        if (key.LastUsedAt is null || key.LastUsedAt <= staleBefore)
        {
            await db.ApiKeys
                .Where(k => k.Id == key.Id && (k.LastUsedAt == null || k.LastUsedAt <= staleBefore))
                .ExecuteUpdateAsync(set => set.SetProperty(k => k.LastUsedAt, now), cancellationToken);
        }

        return new ValidatedKey(key.Id, key.KeyId, key.Scopes);
    }

    /// <summary>
    /// Looks up an active (non-revoked) key by its database ID for cookie principal validation.
    /// </summary>
    public async Task<ValidatedKey?> FindActiveByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var key = await db.ApiKeys.AsNoTracking()
            .SingleOrDefaultAsync(k => k.Id == id && k.RevokedAt == null, cancellationToken);
        return key is null ? null : new ValidatedKey(key.Id, key.KeyId, key.Scopes);
    }
}

/// <summary>
/// Verified API key identity and scopes.
/// </summary>
public sealed record ValidatedKey(Guid Id, string KeyId, IReadOnlyList<string> Scopes);
