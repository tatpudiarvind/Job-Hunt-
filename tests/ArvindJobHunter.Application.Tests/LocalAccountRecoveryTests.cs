using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using Microsoft.Extensions.Logging;

namespace ArvindJobHunter.Application.Tests;

/// <summary>
/// A forgotten password is replaced with the recovery code issued at sign-up. The code is stored only as a hash,
/// works once, and nothing that is typed in is ever written to the log.
/// </summary>
public sealed partial class LocalAccountRecoveryTests
{
    private const string Password = "correct-horse-battery-staple";
    private const string NewPassword = "another-correct-horse-battery";

    private readonly RecordingStore store = new();
    private readonly CapturingLogger log = new();
    private readonly LocalAuthenticationService service;

    public LocalAccountRecoveryTests() => service = new LocalAuthenticationService(store, log);

    private async Task<string> SignedUpAsync()
    {
        var created = await service.SignupAsync("jordan", Password, CancellationToken.None);
        Assert.True(created.Succeeded, created.Refusal);
        return created.RecoveryCode!;
    }

    private Task<AccountChangeResult> ResetWithCodeAsync(string code, string newPassword = NewPassword) =>
        service.ResetPasswordAsync("jordan", null, code, newPassword, CancellationToken.None);

    private async Task<bool> CanSignInAsync(string password) => await service.LoginAsync("jordan", password, CancellationToken.None) is not null;

    [Fact]
    public async Task SigningUp_IssuesARecoveryCode_AndStoresOnlyItsHash()
    {
        var created = await service.SignupAsync(" jordan ", Password, CancellationToken.None);

        Assert.True(created.Succeeded);
        Assert.Matches(RecoveryCodeFormat(), created.RecoveryCode!);
        Assert.True(await service.HasRecoveryCodeAsync(CancellationToken.None));

        var saved = store.Saved!;
        Assert.Equal("jordan", saved.Username);
        Assert.NotEqual("", saved.RecoveryCodeHash);
        Assert.NotEqual("", saved.RecoveryCodeSalt);
        Assert.NotNull(saved.RecoveryCodeIssuedAt);
        Assert.NotEqual(saved.Salt, saved.RecoveryCodeSalt);
        // Neither secret, in any spelling, is in what is written to disk or to the log.
        var written = JsonSerializer.Serialize(saved) + string.Join("\n", log.Messages);
        Assert.DoesNotContain(created.RecoveryCode!, written);
        Assert.DoesNotContain(created.RecoveryCode!.Replace("-", ""), written);
        Assert.DoesNotContain(Password, written);
    }

    [Fact]
    public async Task EveryAccount_GetsACodeOfItsOwn()
    {
        var first = await SignedUpAsync();
        var second = (await new LocalAuthenticationService(new RecordingStore(), new CapturingLogger()).SignupAsync("jordan", Password, CancellationToken.None)).RecoveryCode;

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task AForgottenPassword_IsReplacedWithTheRecoveryCode_WhichWorksOnce()
    {
        var code = await SignedUpAsync();

        var reset = await ResetWithCodeAsync(code);

        Assert.True(reset.Succeeded, reset.Refusal);
        Assert.True(reset.ByRecoveryCode);
        Assert.True(await CanSignInAsync(NewPassword));
        Assert.False(await CanSignInAsync(Password));

        // The code is used up, and the reset handed out the next one.
        Assert.Matches(RecoveryCodeFormat(), reset.RecoveryCode!);
        Assert.NotEqual(code, reset.RecoveryCode);
        var again = await ResetWithCodeAsync(code, "a-third-long-password");
        Assert.False(again.Succeeded);
        Assert.Equal("wrong recovery code", again.Refusal);
        Assert.True(await CanSignInAsync(NewPassword));
        Assert.True((await ResetWithCodeAsync(reset.RecoveryCode!, "a-third-long-password")).Succeeded);
        Assert.True(await CanSignInAsync("a-third-long-password"));
    }

    [Theory]
    [InlineData("lower")]
    [InlineData("spaces")]
    [InlineData("no-dashes")]
    public async Task ARecoveryCode_IsTheSameCode_HoweverItIsTyped(string spelling)
    {
        var code = await SignedUpAsync();
        var typed = spelling switch
        {
            "lower" => code.ToLowerInvariant(),
            "spaces" => $"  {code.Replace('-', ' ')} ",
            _ => code.Replace("-", "")
        };

        Assert.True((await ResetWithCodeAsync(typed)).Succeeded);
    }

    [Fact]
    public async Task AWrongRecoveryCode_ChangesNothing()
    {
        var code = await SignedUpAsync();
        var session = await service.LoginAsync("jordan", Password, CancellationToken.None);
        var saved = store.Saved;
        var wrong = code[..^1] + (code[^1] == 'A' ? 'B' : 'A');

        var reset = await ResetWithCodeAsync(wrong);

        Assert.False(reset.Succeeded);
        Assert.Equal("wrong recovery code", reset.Refusal);
        Assert.Null(reset.RecoveryCode);
        Assert.Same(saved, store.Saved);
        Assert.True(service.TryGetUser(session!.Token, out _));
        Assert.True(await CanSignInAsync(Password));
        // The right code still works afterwards.
        Assert.True((await ResetWithCodeAsync(code)).Succeeded);
    }

    [Fact]
    public async Task AResetWithTheCurrentPassword_KeepsTheRecoveryCode()
    {
        var code = await SignedUpAsync();

        var reset = await service.ResetPasswordAsync("JORDAN", Password, null, NewPassword, CancellationToken.None);

        Assert.True(reset.Succeeded, reset.Refusal);
        Assert.False(reset.ByRecoveryCode);
        Assert.Null(reset.RecoveryCode);
        Assert.True((await ResetWithCodeAsync(code, "a-third-long-password")).Succeeded);
    }

    [Fact]
    public async Task WhenBothAreGiven_TheCurrentPasswordDecides()
    {
        var code = await SignedUpAsync();

        var wrongPassword = await service.ResetPasswordAsync("jordan", "not-the-password", code, NewPassword, CancellationToken.None);
        var rightPassword = await service.ResetPasswordAsync("jordan", Password, "NOT-A-CODE", NewPassword, CancellationToken.None);

        Assert.Equal("wrong current password", wrongPassword.Refusal);
        Assert.True(rightPassword.Succeeded);
        Assert.False(rightPassword.ByRecoveryCode);
    }

    [Fact]
    public async Task APasswordReset_SignsEverySessionOut()
    {
        var code = await SignedUpAsync();
        var first = await service.LoginAsync("jordan", Password, CancellationToken.None);
        var second = await service.LoginAsync("jordan", Password, CancellationToken.None);

        var reset = await ResetWithCodeAsync(code);

        Assert.Equal(2, reset.RevokedSessions);
        Assert.False(service.TryGetUser(first!.Token, out _));
        Assert.False(service.TryGetUser(second!.Token, out _));
    }

    [Fact]
    public async Task AnAccountFromAnEarlierVersion_HasNoRecoveryCode_UntilTheOwnerAsksForOne()
    {
        store.Saved = AccountWithoutRecoveryCode();

        Assert.True(await service.IsConfiguredAsync(CancellationToken.None));
        Assert.False(await service.HasRecoveryCodeAsync(CancellationToken.None));
        Assert.Equal("no recovery code is set for this account", (await ResetWithCodeAsync("AAAAA-AAAAA-AAAAA-AAAAA")).Refusal);
        Assert.True(await CanSignInAsync(Password));

        Assert.Equal("wrong password", (await service.IssueRecoveryCodeAsync("not-the-password", CancellationToken.None)).Refusal);
        Assert.Equal("the password is required", (await service.IssueRecoveryCodeAsync("", CancellationToken.None)).Refusal);
        Assert.False(await service.HasRecoveryCodeAsync(CancellationToken.None));

        var issued = await service.IssueRecoveryCodeAsync(Password, CancellationToken.None);

        Assert.True(issued.Succeeded);
        Assert.Matches(RecoveryCodeFormat(), issued.RecoveryCode!);
        Assert.True(await service.HasRecoveryCodeAsync(CancellationToken.None));
        // The password is untouched by a new code, and the code works.
        Assert.True(await CanSignInAsync(Password));
        Assert.True((await ResetWithCodeAsync(issued.RecoveryCode!)).Succeeded);
    }

    [Fact]
    public async Task AnAccountWithoutACode_GetsItsFirst_WhenThePasswordIsChanged()
    {
        store.Saved = AccountWithoutRecoveryCode();

        var reset = await service.ResetPasswordAsync("jordan", Password, null, NewPassword, CancellationToken.None);

        Assert.True(reset.Succeeded, reset.Refusal);
        Assert.Matches(RecoveryCodeFormat(), reset.RecoveryCode!);
        Assert.True((await ResetWithCodeAsync(reset.RecoveryCode!, "a-third-long-password")).Succeeded);
    }

    [Fact]
    public async Task ANewCode_ReplacesTheEarlierOne()
    {
        var first = await SignedUpAsync();

        var second = (await service.IssueRecoveryCodeAsync(Password, CancellationToken.None)).RecoveryCode!;

        Assert.NotEqual(first, second);
        Assert.Equal("wrong recovery code", (await ResetWithCodeAsync(first)).Refusal);
        Assert.True((await ResetWithCodeAsync(second)).Succeeded);
    }

    [Theory]
    [InlineData("", Password, null, NewPassword, "a username and either the current password or the recovery code are required")]
    [InlineData("jordan", null, null, NewPassword, "a username and either the current password or the recovery code are required")]
    [InlineData("jordan", "", "   ", NewPassword, "a username and either the current password or the recovery code are required")]
    [InlineData("jordan", Password, null, "too-short", "the new password must have at least 12 characters")]
    [InlineData("someone-else", Password, null, NewPassword, "the username does not match the local account")]
    [InlineData("jordan", "not-the-password", null, NewPassword, "wrong current password")]
    public async Task AResetThatIsRefused_SaysWhy_AndChangesNothing(string username, string? currentPassword, string? recoveryCode, string newPassword, string refusal)
    {
        await SignedUpAsync();
        var saved = store.Saved;

        var reset = await service.ResetPasswordAsync(username, currentPassword, recoveryCode, newPassword, CancellationToken.None);

        Assert.False(reset.Succeeded);
        Assert.Equal(refusal, reset.Refusal);
        Assert.Same(saved, store.Saved);
        Assert.True(await CanSignInAsync(Password));
    }

    [Fact]
    public async Task WhatIsTypedIntoAReset_IsNeverLogged()
    {
        var code = await SignedUpAsync();

        await service.ResetPasswordAsync("typed-into-the-wrong-box", "typed-current-password", null, "typed-new-password-1", CancellationToken.None);
        await service.ResetPasswordAsync("jordan", "typed-current-password", null, "typed-new-password-2", CancellationToken.None);
        await service.ResetPasswordAsync("jordan", null, "TYPED-WRONG-CODE0-00000", "typed-new-password-3", CancellationToken.None);
        await service.IssueRecoveryCodeAsync("typed-issue-password", CancellationToken.None);
        var reset = await ResetWithCodeAsync(code);

        var logged = string.Join("\n", log.Messages);
        // Also without the dashes: that is the spelling the service compares, so it is the one most easily logged by mistake.
        foreach (var typed in new[] { "typed-", "TYPED-", "TYPEDWRONGCODE000000", code, code.Replace("-", ""), reset.RecoveryCode!, reset.RecoveryCode!.Replace("-", ""), NewPassword, Password })
        {
            Assert.DoesNotContain(typed, logged, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Password reset rejected for jordan: wrong recovery code", log.Messages);
        Assert.Contains("Password reset for jordan with the recovery code; 0 active session(s) revoked; a new recovery code was issued", log.Messages);
    }

    [Fact]
    public async Task ALoginCheckedAgainstTheOldPassword_WhileAResetIsBeingSaved_OpensNoSession()
    {
        await SignedUpAsync();
        // The owner replaces the password because someone else knows it. The reset is held while it writes the account.
        store.HoldSaves = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reset = service.ResetPasswordAsync("jordan", Password, null, NewPassword, CancellationToken.None);
        Assert.False(reset.IsCompleted);

        // Meanwhile that other person signs in with the old password. It is still the stored one, so it is accepted
        // as correct, and the login waits for the reset before it opens a session.
        var login = service.LoginAsync("jordan", Password, CancellationToken.None);
        Assert.False(login.IsCompleted);

        store.HoldSaves.SetResult();
        Assert.True((await reset).Succeeded);

        // "Changing the password signs every session out" holds for this login too.
        Assert.Null(await login);
        Assert.Contains("Login failed for jordan: the password was changed while it was being checked", log.Messages);
        Assert.False(await CanSignInAsync(Password));
        Assert.True(await CanSignInAsync(NewPassword));
    }

    [Fact]
    public async Task ALoginThatOverlapsANewRecoveryCode_StillOpensItsSession_BecauseThePasswordIsTheSame()
    {
        await SignedUpAsync();
        store.HoldSaves = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var issue = service.IssueRecoveryCodeAsync(Password, CancellationToken.None);
        var login = service.LoginAsync("jordan", Password, CancellationToken.None);
        Assert.False(login.IsCompleted);

        store.HoldSaves.SetResult();
        Assert.True((await issue).Succeeded);

        var session = await login;
        Assert.NotNull(session);
        Assert.True(service.TryGetUser(session.Token, out _));
    }

    [Fact]
    public async Task WhenTheAccountCannotBeSaved_TheOldPasswordAndSessionsStay()
    {
        var code = await SignedUpAsync();
        var session = await service.LoginAsync("jordan", Password, CancellationToken.None);
        store.FailWrites = true;

        await Assert.ThrowsAsync<IOException>(() => ResetWithCodeAsync(code));
        await Assert.ThrowsAsync<IOException>(() => service.IssueRecoveryCodeAsync(Password, CancellationToken.None));

        store.FailWrites = false;
        Assert.True(service.TryGetUser(session!.Token, out _));
        Assert.True(await CanSignInAsync(Password));
        Assert.False(await CanSignInAsync(NewPassword));
        // Nothing was used up: the same code still works once the file can be written.
        Assert.True((await ResetWithCodeAsync(code)).Succeeded);
    }

    [Fact]
    public async Task ASecondSignUp_IsRefused_AndIssuesNoCode()
    {
        var code = await SignedUpAsync();

        var second = await service.SignupAsync("someone-else", "another-long-password", CancellationToken.None);

        Assert.False(second.Succeeded);
        Assert.Null(second.RecoveryCode);
        Assert.Equal("the local account already exists", second.Refusal);
        Assert.True((await ResetWithCodeAsync(code)).Succeeded);
    }

    /// <summary>The account file exactly as earlier versions wrote it: a name, a salt and a password hash.</summary>
    private static LocalAccountRecord AccountWithoutRecoveryCode()
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var stored = JsonSerializer.Serialize(new
        {
            Username = "jordan",
            Salt = Convert.ToBase64String(salt),
            PasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(Password, salt, 210_000, HashAlgorithmName.SHA512, 32))
        });
        return JsonSerializer.Deserialize<LocalAccountRecord>(stored)!;
    }

    // Four groups of five, from letters and digits that are not mistaken for one another: no I, L, O, U, 0 or 1.
    [GeneratedRegex("^[A-HJKMNP-TV-Z2-9]{5}(-[A-HJKMNP-TV-Z2-9]{5}){3}$")]
    private static partial Regex RecoveryCodeFormat();

    private sealed class RecordingStore : IJsonStore<LocalAccountRecord>
    {
        public LocalAccountRecord? Saved { get; set; }
        public bool FailWrites { get; set; }

        /// <summary>When set, a save waits here, as a write to a slow disk does, until the test completes it.</summary>
        public TaskCompletionSource? HoldSaves { get; set; }

        public Task<LocalAccountRecord> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Saved ?? new LocalAccountRecord());

        public async Task SaveAsync(LocalAccountRecord item, CancellationToken cancellationToken)
        {
            if (FailWrites) throw new IOException("The disk is full.");
            if (HoldSaves is { } hold) await hold.Task;
            Saved = item;
        }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken) => Task.FromResult(Saved is not null);
    }

    private sealed class CapturingLogger : ILogger<LocalAuthenticationService>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
