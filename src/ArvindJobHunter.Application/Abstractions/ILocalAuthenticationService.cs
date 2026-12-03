namespace ArvindJobHunter.Application.Abstractions;

public sealed record LocalSession(Guid UserId, string Token, DateTimeOffset ExpiresAt);

public sealed record LocalAccountRecord
{
    public string Username { get; init; } = "";
    public string Salt { get; init; } = "";
    public string PasswordHash { get; init; } = "";

    // The recovery code itself is never stored: only its salted hash, like the password.
    // Empty for an account that has no recovery code (one created by an earlier version).
    public string RecoveryCodeSalt { get; init; } = "";
    public string RecoveryCodeHash { get; init; } = "";
    public DateTimeOffset? RecoveryCodeIssuedAt { get; init; }
}

/// <summary>
/// What became of a request to create the account, change its password or issue a recovery code.
/// </summary>
/// <param name="Refusal">Why it was refused, in fixed words that never contain what was typed. Null on success.</param>
/// <param name="RecoveryCode">A recovery code issued by this request. It is returned once and cannot be read again.</param>
/// <param name="ByRecoveryCode">True when a password reset was authorised by the recovery code, which is thereby used up.</param>
/// <param name="RevokedSessions">Sessions signed out by a password reset.</param>
public sealed record AccountChangeResult(bool Succeeded, string? Refusal = null, string? RecoveryCode = null, bool ByRecoveryCode = false, int RevokedSessions = 0)
{
    public static AccountChangeResult Refused(string reason) => new(false, reason);
}

public interface ILocalAuthenticationService
{
    Task<bool> IsConfiguredAsync(CancellationToken cancellationToken);

    /// <summary>True when the account has a recovery code. False for an account created before recovery codes existed.</summary>
    Task<bool> HasRecoveryCodeAsync(CancellationToken cancellationToken);

    Task<AccountChangeResult> SetupAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary>Creates the one local account and issues its recovery code.</summary>
    Task<AccountChangeResult> SignupAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Sets a new password for whoever proves to be the account's owner with the current password or with the
    /// recovery code. A recovery code works once: using it issues a new one.
    /// </summary>
    Task<AccountChangeResult> ResetPasswordAsync(string username, string? currentPassword, string? recoveryCode, string newPassword, CancellationToken cancellationToken);

    /// <summary>Replaces the recovery code for the signed-in owner, who confirms with the password.</summary>
    Task<AccountChangeResult> IssueRecoveryCodeAsync(string password, CancellationToken cancellationToken);

    Task<LocalSession?> LoginAsync(string username, string password, CancellationToken cancellationToken);
    bool TryGetUser(string token, out LocalSession session);
    void Logout(string token);
}
