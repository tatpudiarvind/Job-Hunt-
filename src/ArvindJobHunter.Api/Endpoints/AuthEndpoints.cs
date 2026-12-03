using System.Security.Claims;
using ArvindJobHunter.Api.Auth;
using ArvindJobHunter.Application.Abstractions;
using ArvindJobHunter.Application.Features;
using ArvindJobHunter.Contracts.Api;
using ArvindJobHunter.Domain;

namespace ArvindJobHunter.Api.Endpoints;

public static class AuthEndpoints
{
    private const string Account = "LocalAccount";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth").WithTags("Auth").AllowAnonymous();

        group.MapGet("/status", async (HttpContext context, ILocalAuthenticationService service, CancellationToken ct) =>
        {
            var authenticated = context.User.Identity?.IsAuthenticated == true;
            return Results.Ok(new AuthStatusResponse(await service.IsConfiguredAsync(ct), authenticated, authenticated ? await service.HasRecoveryCodeAsync(ct) : null));
        });

        // Whoever calls these first owns the workspace, so both are limited like the other account endpoints.
        group.MapPost("/setup", async Task<IResult> (AuthRequest request, ILocalAuthenticationService service, AuditService audit, CancellationToken ct) =>
            await AccountCreatedAsync(await service.SetupAsync(request.Username, request.Password, ct), audit,
                "Setup requires a username and a password of at least 12 characters, and can only run once."))
            .RequireRateLimiting("auth");

        group.MapPost("/signup", async Task<IResult> (AuthRequest request, ILocalAuthenticationService service, AuditService audit, CancellationToken ct) =>
            await AccountCreatedAsync(await service.SignupAsync(request.Username, request.Password, ct), audit,
                "Sign up requires a username and a password of at least 12 characters, and is only available before the local account is created."))
            .RequireRateLimiting("auth");

        group.MapPost("/reset-password", async Task<IResult> (ResetPasswordRequest request, ILocalAuthenticationService service, AuditService audit, CancellationToken ct) =>
        {
            var result = await service.ResetPasswordAsync(request.Username, request.CurrentPassword, request.RecoveryCode, request.NewPassword, ct);
            if (!result.Succeeded)
            {
                // The reason is recorded for the owner. The caller is told only what a reset needs, not what was wrong.
                await audit.RecordAsync(LocalUser.Id, "PASSWORD_RESET_REJECTED", Account, "local", "BLOCKED", result.Refusal, CancellationToken.None);
                return Results.BadRequest(new { error = "Reset password requires the existing username, the current password or the recovery code, and a new password of at least 12 characters." });
            }

            await audit.RecordAsync(LocalUser.Id, "PASSWORD_RESET", Account, "local", "SUCCESS",
                $"With the {(result.ByRecoveryCode ? "recovery code" : "current password")}; {result.RevokedSessions} session(s) signed out{(result.RecoveryCode is null ? "" : "; a new recovery code was issued")}",
                CancellationToken.None);
            return Results.Ok(new RecoveryCodeResponse(result.RecoveryCode));
        }).RequireRateLimiting("auth");

        group.MapPost("/login", async Task<IResult> (AuthRequest request, ILocalAuthenticationService service, CancellationToken ct) =>
        {
            var session = await service.LoginAsync(request.Username, request.Password, ct);
            return session is null ? Results.Unauthorized() : Results.Ok(new SessionResponse(session.Token, session.ExpiresAt, session.UserId));
        }).RequireRateLimiting("auth");

        group.MapPost("/logout", (ClaimsPrincipal user, ILocalAuthenticationService service) =>
        {
            if (user.SessionToken() is { } token) service.Logout(token);
            return Results.NoContent();
        });

        // Outside the anonymous group: only the signed-in owner, confirming with the password, gets a new code.
        endpoints.MapPost("/api/auth/recovery-code", async Task<IResult> (IssueRecoveryCodeRequest request, ClaimsPrincipal user, ILocalAuthenticationService service, AuditService audit, CancellationToken ct) =>
        {
            var result = await service.IssueRecoveryCodeAsync(request.Password, ct);
            if (!result.Succeeded)
            {
                await audit.RecordAsync(user.UserId(), "RECOVERY_CODE_REJECTED", Account, "local", "BLOCKED", result.Refusal, CancellationToken.None);
                return Results.BadRequest(new { error = "A new recovery code requires your current password." });
            }

            await audit.RecordAsync(user.UserId(), "RECOVERY_CODE_ISSUED", Account, "local", "SUCCESS", "An earlier recovery code no longer works", CancellationToken.None);
            return Results.Ok(new RecoveryCodeResponse(result.RecoveryCode));
        }).WithTags("Auth").RequireAuthorization().RequireRateLimiting("auth");

        return endpoints;
    }

    private static async Task<IResult> AccountCreatedAsync(AccountChangeResult result, AuditService audit, string error)
    {
        if (!result.Succeeded) return Results.BadRequest(new { error });
        await audit.RecordAsync(LocalUser.Id, "ACCOUNT_CREATED", Account, "local", "SUCCESS", "A recovery code was issued", CancellationToken.None);
        return Results.Ok(new RecoveryCodeResponse(result.RecoveryCode));
    }
}
