using System.Collections.Concurrent;
using System.Security.Cryptography;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Domain;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Features;

/// <summary>
/// The one local account: its password, its sessions and its recovery code. Passwords and recovery codes are stored
/// only as salted hashes, and neither they nor anything typed into the username box is ever logged.
/// </summary>
public sealed class LocalAuthenticationService(IJsonStore<LocalAccountRecord> store, ILogger<LocalAuthenticationService> logger) : ILocalAuthenticationService
{
    private const int Iterations = 210_000;
    private const int MinimumPasswordLength = 12;

    // Letters and digits that are not mistaken for one another when a code is copied by hand: no I, L, O, U, 0 or 1.
    private const string RecoveryAlphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
    private const int RecoveryCodeGroups = 4;
    private const int RecoveryCodeGroupLength = 5;

    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
    private readonly ConcurrentDictionary<string, LocalSession> sessions = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim gate = new(1, 1);
    private LocalAccountRecord? account;

    public async Task<bool> IsConfiguredAsync(CancellationToken cancellationToken) =>
        (await AccountAsync(cancellationToken)).Username.Length > 0;

    public async Task<bool> HasRecoveryCodeAsync(CancellationToken cancellationToken) =>
        (await AccountAsync(cancellationToken)).RecoveryCodeHash.Length > 0;

    public Task<AccountChangeResult> SetupAsync(string username, string password, CancellationToken cancellationToken) =>
        SignupAsync(username, password, cancellationToken);

    public async Task<AccountChangeResult> SignupAsync(string username, string password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username) || !IsAcceptablePassword(password))
        {
            return Refuse("Sign-up", $"a username and a password of at least {MinimumPasswordLength} characters are required");
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            account ??= await store.LoadAsync(cancellationToken);
            if (account.Username.Length > 0) return Refuse("Sign-up", "the local account already exists");

            var recoveryCode = NewRecoveryCode();
            var created = WithRecoveryCode(WithPassword(new LocalAccountRecord { Username = username.Trim() }, password), recoveryCode);
            await store.SaveAsync(created, cancellationToken);
            account = created;
            logger.LogInformation("Local account {Username} created; a recovery code was issued", created.Username);
            return new AccountChangeResult(true, RecoveryCode: recoveryCode);
        }
        finally { gate.Release(); }
    }

    public async Task<AccountChangeResult> ResetPasswordAsync(string username, string? currentPassword, string? recoveryCode, string newPassword, CancellationToken cancellationToken)
    {
        // The current password decides when both are given; the recovery code is for when it is forgotten.
        var byRecoveryCode = string.IsNullOrEmpty(currentPassword) && !string.IsNullOrWhiteSpace(recoveryCode);
        if (string.IsNullOrWhiteSpace(username) || (string.IsNullOrEmpty(currentPassword) && !byRecoveryCode))
        {
            return Refuse("Password reset", "a username and either the current password or the recovery code are required");
        }

        if (!IsAcceptablePassword(newPassword))
        {
            return Refuse("Password reset", $"the new password must have at least {MinimumPasswordLength} characters");
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            account ??= await store.LoadAsync(cancellationToken);
            if (account.Username.Length == 0 || !string.Equals(account.Username, username.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                // The typed name is not logged: people sometimes type a password into the username box.
                return Refuse("Password reset", "the username does not match the local account");
            }

            if (byRecoveryCode)
            {
                if (account.RecoveryCodeHash.Length == 0) return Refuse("Password reset", "no recovery code is set for this account", account.Username);
                if (!Matches(NormalizeRecoveryCode(recoveryCode!), account.RecoveryCodeSalt, account.RecoveryCodeHash))
                {
                    return Refuse("Password reset", "wrong recovery code", account.Username);
                }
            }
            else if (!Matches(currentPassword!, account.Salt, account.PasswordHash))
            {
                return Refuse("Password reset", "wrong current password", account.Username);
            }

            // A recovery code works once, so using it issues the next one. An account that never had one gets its first.
            var nextRecoveryCode = byRecoveryCode || account.RecoveryCodeHash.Length == 0 ? NewRecoveryCode() : null;
            var updated = WithPassword(account, newPassword);
            if (nextRecoveryCode is not null) updated = WithRecoveryCode(updated, nextRecoveryCode);

            // Stored first: if the file cannot be written, the old password and the old sessions stay as they are.
            await store.SaveAsync(updated, cancellationToken);
            account = updated;
            var revoked = sessions.Count;
            sessions.Clear();
            logger.LogWarning("Password reset for {Username} with the {Proof}; {RevokedSessions} active session(s) revoked{NewCodeNote}",
                updated.Username, byRecoveryCode ? "recovery code" : "current password", revoked, nextRecoveryCode is null ? "" : "; a new recovery code was issued");
            return new AccountChangeResult(true, RecoveryCode: nextRecoveryCode, ByRecoveryCode: byRecoveryCode, RevokedSessions: revoked);
        }
        finally { gate.Release(); }
    }

    public async Task<AccountChangeResult> IssueRecoveryCodeAsync(string password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(password)) return Refuse("New recovery code", "the password is required");

        await gate.WaitAsync(cancellationToken);
        try
        {
            account ??= await store.LoadAsync(cancellationToken);
            if (account.Username.Length == 0) return Refuse("New recovery code", "no local account exists yet");
            if (!Matches(password, account.Salt, account.PasswordHash)) return Refuse("New recovery code", "wrong password", account.Username);

            var recoveryCode = NewRecoveryCode();
            var updated = WithRecoveryCode(account, recoveryCode);
            await store.SaveAsync(updated, cancellationToken);
            account = updated;
            logger.LogWarning("A new recovery code was issued for {Username}; an earlier one no longer works", updated.Username);
            return new AccountChangeResult(true, RecoveryCode: recoveryCode);
        }
        finally { gate.Release(); }
    }

    public async Task<LocalSession?> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        var configured = await AccountAsync(cancellationToken);
        var failure = configured.Username.Length == 0 ? "no local account exists yet"
            : string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password) ? "username or password missing"
            : !string.Equals(configured.Username, username.Trim(), StringComparison.OrdinalIgnoreCase) ? "unknown username"
            : !Matches(password, configured.Salt, configured.PasswordHash) ? "wrong password"
            : null;
        if (failure is not null)
        {
            // Only the account's own name is logged; an unmatched entry may be a password typed into the username box.
            if (failure == "wrong password") logger.LogWarning("Login failed for {Username}: {Reason}", configured.Username, failure);
            else logger.LogWarning("Login failed: {Reason}", failure);
            return null;
        }

        PruneExpired();
        var session = new LocalSession(LocalUser.Id, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow.Add(SessionLifetime));
        // A password reset signs every session out. Checking the password takes a moment, and a reset can finish in
        // that moment. The session is therefore opened under the same lock as a reset, and only when the password
        // it was checked against is still the account's password.
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (account is null || account.PasswordHash != configured.PasswordHash || account.Salt != configured.Salt)
            {
                logger.LogWarning("Login failed for {Username}: the password was changed while it was being checked", configured.Username);
                return null;
            }

            sessions[session.Token] = session;
        }
        finally { gate.Release(); }

        logger.LogInformation("Login succeeded for {Username}; session valid until {ExpiresAt:u}", configured.Username, session.ExpiresAt);
        return session;
    }

    public bool TryGetUser(string token, out LocalSession session)
    {
        if (sessions.TryGetValue(token, out var found) && found.ExpiresAt > DateTimeOffset.UtcNow)
        {
            session = found;
            return true;
        }

        if (found is not null && sessions.TryRemove(token, out _))
        {
            logger.LogInformation("Session expired at {ExpiresAt:u}; the user must sign in again", found.ExpiresAt);
        }

        session = null!;
        return false;
    }

    public void Logout(string token)
    {
        if (sessions.TryRemove(token, out _)) logger.LogInformation("Signed out; session ended");
    }

    private static bool IsAcceptablePassword(string? password) => password is { Length: >= MinimumPasswordLength };

    /// <summary>Logs the refusal and hands the same reason to the caller. Only the account's own name is ever logged.</summary>
    private AccountChangeResult Refuse(string operation, string reason, string? accountName = null)
    {
        if (accountName is null) logger.LogWarning("{Operation} rejected: {Reason}", operation, reason);
        else logger.LogWarning("{Operation} rejected for {Username}: {Reason}", operation, accountName, reason);
        return AccountChangeResult.Refused(reason);
    }

    private void PruneExpired()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var expired in sessions.Where(s => s.Value.ExpiresAt <= now).Select(s => s.Key).ToList())
        {
            sessions.TryRemove(expired, out _);
        }
    }

    private static LocalAccountRecord WithPassword(LocalAccountRecord record, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return record with { Salt = Convert.ToBase64String(salt), PasswordHash = Convert.ToBase64String(Hash(password, salt)) };
    }

    private static LocalAccountRecord WithRecoveryCode(LocalAccountRecord record, string recoveryCode)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return record with
        {
            RecoveryCodeSalt = Convert.ToBase64String(salt),
            RecoveryCodeHash = Convert.ToBase64String(Hash(NormalizeRecoveryCode(recoveryCode), salt)),
            RecoveryCodeIssuedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>Twenty characters in four groups, about 98 bits: "K7QXM-2RWHD-9TBNC-P4VGA".</summary>
    private static string NewRecoveryCode() =>
        string.Join('-', Enumerable.Range(0, RecoveryCodeGroups).Select(_ =>
            string.Concat(Enumerable.Range(0, RecoveryCodeGroupLength).Select(_ => RecoveryAlphabet[RandomNumberGenerator.GetInt32(RecoveryAlphabet.Length)]))));

    /// <summary>A code is the same code however it is typed: in lower case, with spaces, or without its dashes.</summary>
    private static string NormalizeRecoveryCode(string code) =>
        string.Concat(code.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant));

    private static bool Matches(string secret, string salt, string hash) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(hash), Hash(secret, Convert.FromBase64String(salt)));

    private static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA512, 32);

    private async Task<LocalAccountRecord> AccountAsync(CancellationToken cancellationToken)
    {
        if (account is not null) return account;
        await gate.WaitAsync(cancellationToken);
        try { return account ??= await store.LoadAsync(cancellationToken); }
        finally { gate.Release(); }
    }
}
