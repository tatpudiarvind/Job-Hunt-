using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArvindJobHunter.Api.Tests;

/// <summary>
/// The account and the host it is served from. The API answers only requests that name this computer; the account
/// is created once, with a recovery code that is shown once; and a password is replaced only by someone who knows
/// the current one or holds that code. Every such change is in the audit trail, without anything that was typed.
/// </summary>
public sealed partial class AccountAndHostHardeningApiTests
{
    private const string Password = "correct-horse-battery-staple";
    private const string NewPassword = "another-correct-horse-battery";

    [Theory]
    [InlineData("evil.example")]
    [InlineData("evil.example:5228")]
    [InlineData("localhost.evil.example")]
    [InlineData("192.168.1.20:5228")]
    public async Task ARequestThatNamesAnotherHost_IsRefused_BeforeItReachesAnEndpoint(string host)
    {
        using var factory = new ApiFactory();
        var spoofed = factory.CreateClient();
        spoofed.DefaultRequestHeaders.Host = host;

        Assert.Equal(HttpStatusCode.BadRequest, (await spoofed.GetAsync("/api/auth/status")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await spoofed.GetAsync("/health")).StatusCode);
        // The request that matters most: creating the account before its owner does.
        Assert.Equal(HttpStatusCode.BadRequest, (await spoofed.PostAsJsonAsync("/api/auth/setup", new { username = "intruder", password = Password })).StatusCode);

        var status = await factory.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/status");
        Assert.False(status.GetProperty("configured").GetBoolean());
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost:5228")]
    [InlineData("127.0.0.1:5228")]
    [InlineData("[::1]:5228")]
    public async Task ARequestThatNamesThisComputer_IsAnswered(string host)
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Host = host;

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/status")).StatusCode);
    }

    [Fact]
    public async Task AnAccountRequest_MustBeJson_SoAPageOnAnotherSiteCannotSendOneUnasked()
    {
        // A browser lets any page post plain text or a form to another site without asking that site first. JSON is
        // different: the browser asks first, and the API's answer allows only its own web app.
        using var factory = new ApiFactory();
        var client = factory.CreateClient();
        var body = JsonSerializer.Serialize(new { username = "intruder", password = Password });

        var asText = await client.PostAsync("/api/auth/setup", new StringContent(body, Encoding.UTF8, "text/plain"));
        var asForm = await client.PostAsync("/api/auth/setup", new FormUrlEncodedContent(new Dictionary<string, string> { ["username"] = "intruder", ["password"] = Password }));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, asText.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, asForm.StatusCode);
        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/auth/status")).GetProperty("configured").GetBoolean());

        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/auth/setup");
        preflight.Headers.Add("Origin", "https://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
        Assert.False((await client.SendAsync(preflight)).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task CreatingTheAccount_IsLimited_LikeTheOtherAccountRequests()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 10; attempt++)
        {
            var refused = await client.PostAsJsonAsync("/api/auth/setup", new { username = "jordan", password = "too-short" });
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        // The eleventh request within the minute is turned away without being looked at, even though it is valid.
        var limited = await client.PostAsJsonAsync("/api/auth/setup", new { username = "jordan", password = Password });
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/auth/status")).GetProperty("configured").GetBoolean());
    }

    [Theory]
    [InlineData("/api/auth/setup")]
    [InlineData("/api/auth/signup")]
    public async Task CreatingTheAccount_ReturnsItsRecoveryCodeOnce_StoresOnlyAHash_AndIsAudited(string path)
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();

        var created = await client.PostAsJsonAsync(path, new { username = "jordan", password = Password });

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var code = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!;
        Assert.Matches(RecoveryCodeFormat(), code);

        // On disk there is a hash of the code and of the password, and neither of the two.
        var stored = await File.ReadAllTextAsync(Path.Combine(factory.DataDirectory, "account.json"));
        Assert.Contains("recoveryCodeHash", stored);
        Assert.DoesNotContain(code, stored);
        Assert.DoesNotContain(code.Replace("-", ""), stored);
        Assert.DoesNotContain(Password, stored);

        // Nobody is told about the code without signing in; the owner is told that one exists, not what it is.
        var anonymous = await client.GetFromJsonAsync<JsonElement>("/api/auth/status");
        Assert.Equal(JsonValueKind.Null, anonymous.GetProperty("recoveryCodeSet").ValueKind);
        await SignInAsync(client, Password);
        Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/auth/status")).GetProperty("recoveryCodeSet").GetBoolean());

        var audit = await AuditAsync(client);
        var entry = Assert.Single(audit, e => e.Action == "ACCOUNT_CREATED");
        Assert.Equal(("LocalAccount", "SUCCESS", "A recovery code was issued"), (entry.TargetType, entry.Outcome, entry.Details));
        Assert.DoesNotContain(audit, e => (e.Details ?? "").Contains(code, StringComparison.Ordinal));

        // A second account cannot be created, by either route.
        Assert.Equal(HttpStatusCode.BadRequest, (await factory.CreateClient().PostAsJsonAsync(path, new { username = "someone-else", password = Password })).StatusCode);
    }

    [Fact]
    public async Task AForgottenPassword_IsReplacedWithTheRecoveryCode_Once_AndTheResetIsAudited()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();
        var code = await CreateAccountAsync(client);
        await SignInAsync(client, Password);

        var reset = await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = code.ToLowerInvariant(), newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var nextCode = (await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!;
        Assert.Matches(RecoveryCodeFormat(), nextCode);
        Assert.NotEqual(code, nextCode);
        // Whoever was signed in is signed out, and only the new password works.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/jobs")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "jordan", password = Password })).StatusCode);
        await SignInAsync(client, NewPassword);

        // The code that was used is used up.
        var again = await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = code, newPassword = "a-third-long-password" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        var audit = await AuditAsync(client);
        var done = Assert.Single(audit, e => e.Action == "PASSWORD_RESET");
        Assert.Equal(("LocalAccount", "SUCCESS", "With the recovery code; 1 session(s) signed out; a new recovery code was issued"), (done.TargetType, done.Outcome, done.Details));
        var rejected = Assert.Single(audit, e => e.Action == "PASSWORD_RESET_REJECTED");
        Assert.Equal(("BLOCKED", "wrong recovery code"), (rejected.Outcome, rejected.Details));
        // Nothing that was typed is in the audit trail or in the account file, with or without the dashes of a code.
        var recorded = string.Join("\n", audit.Select(e => e.Details)) + await File.ReadAllTextAsync(Path.Combine(factory.DataDirectory, "account.json"));
        foreach (var typed in new[] { code, code.Replace("-", ""), nextCode, nextCode.Replace("-", ""), Password, NewPassword, "a-third-long-password" })
        {
            Assert.DoesNotContain(typed, recorded, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AWrongRecoveryCodeOrPassword_ChangesNothing_AndIsRecordedWithoutWhatWasTyped()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();
        var code = await CreateAccountAsync(client);
        await SignInAsync(client, Password);
        var anonymous = factory.CreateClient();

        var wrongCode = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = "TYPED-WRONG-CODE2-22222", newPassword = NewPassword });
        var wrongPassword = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", currentPassword = "typed-wrong-password", newPassword = NewPassword });
        var wrongName = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "typed-into-the-wrong-box", recoveryCode = code, newPassword = NewPassword });
        var nothing = await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", newPassword = NewPassword });

        foreach (var response in new[] { wrongCode, wrongPassword, wrongName, nothing })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            // The caller is told what a reset needs, not which part was wrong.
            var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString();
            Assert.Equal("Reset password requires the existing username, the current password or the recovery code, and a new password of at least 12 characters.", error);
        }

        // The session and the password are as they were.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/jobs")).StatusCode);
        var rejected = (await AuditAsync(client)).Where(e => e.Action == "PASSWORD_RESET_REJECTED").OrderBy(e => e.At).ToList();
        Assert.Equal(
            ["wrong recovery code", "wrong current password", "the username does not match the local account", "a username and either the current password or the recovery code are required"],
            rejected.Select(e => e.Details));
        Assert.All(rejected, e => Assert.Equal("BLOCKED", e.Outcome));
        var recorded = string.Join("\n", (await AuditAsync(client)).Select(e => e.Details));
        foreach (var typed in new[] { "typed-", "TYPEDWRONGCODE222222", code, code.Replace("-", ""), NewPassword })
        {
            Assert.DoesNotContain(typed, recorded, StringComparison.OrdinalIgnoreCase);
        }

        // The right code still works after the wrong attempts.
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = code, newPassword = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task AResetWithTheCurrentPassword_StillWorks_AndKeepsTheRecoveryCode()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();
        var code = await CreateAccountAsync(client);

        var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", currentPassword = Password, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").ValueKind);
        await SignInAsync(client, NewPassword);
        Assert.Equal("With the current password; 0 session(s) signed out", Assert.Single(await AuditAsync(client), e => e.Action == "PASSWORD_RESET").Details);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = code, newPassword = "a-third-long-password" })).StatusCode);
    }

    [Fact]
    public async Task ANewRecoveryCode_IsGivenOnlyToTheSignedInOwnerWhoConfirmsWithThePassword()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();
        var code = await CreateAccountAsync(client);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/recovery-code", new { password = Password })).StatusCode);
        await SignInAsync(client, Password);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/recovery-code", new { password = "typed-wrong-password" })).StatusCode);

        var issued = await client.PostAsJsonAsync("/api/auth/recovery-code", new { password = Password });

        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var nextCode = (await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!;
        Assert.Matches(RecoveryCodeFormat(), nextCode);
        Assert.NotEqual(code, nextCode);
        // The session stays, and so does the password.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/jobs")).StatusCode);

        var audit = await AuditAsync(client);
        var refused = Assert.Single(audit, e => e.Action == "RECOVERY_CODE_REJECTED");
        Assert.Equal(("BLOCKED", "wrong password"), (refused.Outcome, refused.Details));
        Assert.Equal("An earlier recovery code no longer works", Assert.Single(audit, e => e.Action == "RECOVERY_CODE_ISSUED").Details);
        Assert.DoesNotContain(audit, e => new[] { nextCode, nextCode.Replace("-", ""), "typed-" }.Any(typed => (e.Details ?? "").Contains(typed, StringComparison.OrdinalIgnoreCase)));

        // The earlier code no longer resets the password; the new one does.
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = code, newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = nextCode, newPassword = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task AnAccountFromAnEarlierVersion_SignsInAsBefore_AndCanBeGivenARecoveryCode()
    {
        // account.json exactly as earlier versions wrote it: no recovery code at all.
        var directory = Path.Combine(Path.GetTempPath(), $"ajh-account-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            var hash = Rfc2898DeriveBytes.Pbkdf2(Password, salt, 210_000, HashAlgorithmName.SHA512, 32);
            await File.WriteAllTextAsync(Path.Combine(directory, "account.json"), $$"""
                {
                  "schemaVersion": 1,
                  "lastUpdated": "2026-10-19T09:00:00+00:00",
                  "data": { "username": "jordan", "salt": "{{Convert.ToBase64String(salt)}}", "passwordHash": "{{Convert.ToBase64String(hash)}}" }
                }
                """);

            using var factory = new PreparedDirectoryFactory(directory);
            var client = factory.CreateClient();
            await SignInAsync(client, Password);

            Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/auth/status")).GetProperty("recoveryCodeSet").GetBoolean());
            Assert.Equal(HttpStatusCode.BadRequest, (await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = "AAAAA-AAAAA-AAAAA-AAAAA", newPassword = NewPassword })).StatusCode);

            var issued = await client.PostAsJsonAsync("/api/auth/recovery-code", new { password = Password });

            Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
            Assert.True((await client.GetFromJsonAsync<JsonElement>("/api/auth/status")).GetProperty("recoveryCodeSet").GetBoolean());
            var code = (await issued.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!;
            Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().PostAsJsonAsync("/api/auth/reset-password", new { username = "jordan", recoveryCode = code, newPassword = NewPassword })).StatusCode);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public async Task WhatAPageOnAnotherSiteSends_IsRefused_BeforeItCountsAgainstTheAccountLimit()
    {
        using var factory = new ApiFactory();
        var client = factory.CreateClient();

        // What a page on another site can send without asking: a post that looks like a form, to which the browser
        // adds the page it comes from. "null" is what it adds for a local file or a sandboxed frame.
        for (var attempt = 1; attempt <= 12; attempt++)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, attempt % 3 == 0 ? "/api/auth/reset-password" : "/api/auth/login") { Content = new StringContent("x", Encoding.UTF8, "text/plain") };
            request.Headers.Add("Origin", attempt % 2 == 0 ? "https://evil.example" : "null");

            var refused = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("Request from another site", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        }

        // Twelve are more than the ten a minute allows. None was counted: the owner still creates the account and signs in.
        await CreateAccountAsync(client);
        await SignInAsync(client, Password);
        // Reading is not refused: it changes nothing, and the browser does not hand the answer to that page.
        var read = new HttpRequestMessage(HttpMethod.Get, "/api/auth/status");
        read.Headers.Add("Origin", "https://evil.example");
        var answered = await client.SendAsync(read);
        Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
        Assert.False(answered.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("http://localhost:4200")]
    [InlineData("HTTP://LOCALHOST:4200")]
    [InlineData("http://localhost")]
    public async Task WhatTheAppsOwnPagesSend_IsAnswered(string origin)
    {
        // The web app (Web:BaseUrl), in whatever case the browser writes it, and a page served by the API itself.
        using var factory = new ApiFactory();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/setup") { Content = JsonContent.Create(new { username = "jordan", password = Password }) };
        request.Headers.Add("Origin", origin);

        var created = await factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(";")]
    [InlineData(" ; ")]
    public async Task WithoutAnyAllowedHost_OnlyThisComputerIsAnswered(string allowedHosts)
    {
        // The setting is there but names no host, as after a slip in appsettings.json. The framework would answer
        // every host then; the API keeps answering this computer only.
        var directory = Path.Combine(Path.GetTempPath(), $"ajh-account-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = new PreparedDirectoryFactory(directory, allowedHosts);
            var named = factory.CreateClient();
            named.DefaultRequestHeaders.Host = "127.0.0.1:5228";
            var other = factory.CreateClient();
            other.DefaultRequestHeaders.Host = "evil.example";

            Assert.Equal(HttpStatusCode.OK, (await named.GetAsync("/api/auth/status")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await factory.CreateClient().GetAsync("/api/auth/status")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await other.GetAsync("/api/auth/status")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/auth/setup", new { username = "intruder", password = Password })).StatusCode);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { /* best effort */ }
        }
    }

    [Theory]
    [InlineData("*")]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    [InlineData("localhost;*")]
    public async Task TurningTheHostCheckOff_IsPossible_AndIsWarnedAboutAtEveryStart(string allowedHosts)
    {
        // Each of the three stands for every host, alone or among other names.
        var directory = Path.Combine(Path.GetTempPath(), $"ajh-account-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var factory = new PreparedDirectoryFactory(directory, allowedHosts);
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Host = "job-hunter.internal.example";

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/status")).StatusCode);

            var log = "";
            for (var attempt = 0; attempt < 100 && !log.Contains("the API answers requests that name any host", StringComparison.Ordinal); attempt++)
            {
                await Task.Delay(100);
                log = string.Concat(Directory.GetFiles(Path.Combine(directory, "logs"), "jobhunter-api-*.md").Select(ReadShared));
            }

            var warning = log.Split('\n').Single(line => line.Contains("the API answers requests that name any host", StringComparison.Ordinal));
            Assert.Contains("| ⚠️ WARN | Api.Startup | AllowedHosts is ", warning);
            Assert.Contains(allowedHosts, warning);
            Assert.Contains("localhost;127.0.0.1;[::1]", warning);
        }
        finally
        {
            try { Directory.Delete(directory, true); } catch { /* best effort */ }
        }
    }

    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static async Task<string> CreateAccountAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/auth/setup", new { username = "jordan", password = Password });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!;
    }

    private static async Task SignInAsync(HttpClient client, string password)
    {
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "jordan", password });
        Assert.True(login.IsSuccessStatusCode, await login.Content.ReadAsStringAsync());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
    }

    private sealed record AuditEntry(string Action, string TargetType, string Outcome, string? Details, DateTimeOffset At);

    private static async Task<List<AuditEntry>> AuditAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/audit-logs")).EnumerateArray()
            .Select(e => new AuditEntry(e.GetProperty("action").GetString()!, e.GetProperty("targetType").GetString()!, e.GetProperty("outcome").GetString()!,
                e.GetProperty("details").GetString(), e.GetProperty("at").GetDateTimeOffset()))
            .ToList();

    // Four groups of five, from letters and digits that are not mistaken for one another: no I, L, O, U, 0 or 1.
    [GeneratedRegex("^[A-HJKMNP-TV-Z2-9]{5}(-[A-HJKMNP-TV-Z2-9]{5}){3}$")]
    private static partial Regex RecoveryCodeFormat();

    /// <summary>The API on a data directory the test filled in beforehand and removes itself.</summary>
    private sealed class PreparedDirectoryFactory : WebApplicationFactory<Program>
    {
        public PreparedDirectoryFactory(string dataDirectory, string? allowedHosts = null)
        {
            Environment.SetEnvironmentVariable("Storage__DataDirectory", dataDirectory);
            Environment.SetEnvironmentVariable("Runtime__Mode", "DEMO");
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", "Demo");
            Environment.SetEnvironmentVariable("AllowedHosts", allowedHosts);
            _ = Server;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Development");

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Environment.SetEnvironmentVariable("Storage__DataDirectory", null);
            Environment.SetEnvironmentVariable("Runtime__Mode", null);
            Environment.SetEnvironmentVariable("Runtime__LlmProvider", null);
            Environment.SetEnvironmentVariable("AllowedHosts", null);
        }
    }
}
