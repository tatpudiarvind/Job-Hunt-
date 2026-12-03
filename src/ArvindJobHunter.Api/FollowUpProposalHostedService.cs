using System.Globalization;
using ArvindJobHunter.Application.Features;

namespace ArvindJobHunter.Api;

/// <summary>
/// Looks for follow-up reminders that have fallen due, at start-up and then at a fixed interval, and has
/// <see cref="FollowUpProposalService"/> propose a draft for each. It writes drafts only: asking for approval and
/// sending stay with the user. <c>FollowUps:ProposeDrafts</c> (true by default) turns it on or off, and
/// <c>FollowUps:CheckEveryMinutes</c> (60 by default, from 5 to 1,440) sets the interval.
/// </summary>
public sealed class FollowUpProposalHostedService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<FollowUpProposalHostedService> logger,
    TimeProvider? clock = null,
    FollowUpTaskStatus? status = null) : BackgroundService
{
    public const int DefaultMinutes = 60;
    public const int FewestMinutes = 5;
    public const int MostMinutes = 1440;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var (proposeDrafts, every) = ReadSettings(configuration, logger);
        status?.Started(proposeDrafts, every);
        if (!proposeDrafts)
        {
            logger.LogInformation("Follow-up drafts are not proposed for due reminders: FollowUps:ProposeDrafts is off");
            return Task.CompletedTask;
        }

        logger.LogInformation("Follow-up drafts are proposed for due reminders at start-up and every {Minutes} minute(s); none is sent or put up for approval",
            every.TotalMinutes);
        return RunAsync(ProposeOnceAsync, every, clock ?? TimeProvider.System, logger, stoppingToken);
    }

    private async Task ProposeOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FollowUpProposalService>().ProposeDueAsync(cancellationToken);
            status?.Ran((clock ?? TimeProvider.System).GetUtcNow(), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            status?.Ran((clock ?? TimeProvider.System).GetUtcNow(), ex.Message);
            throw;
        }
    }

    /// <summary>
    /// Runs <paramref name="check"/> now, then each time <paramref name="every"/> has passed by <paramref name="clock"/>,
    /// until stopped. A check that fails is logged, and the next one runs as planned.
    /// </summary>
    public static async Task RunAsync(Func<CancellationToken, Task> check, TimeSpan every, TimeProvider clock, ILogger logger, CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(every, clock);
        do
        {
            try
            {
                await check(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Due follow-up reminders could not be checked; the next check tries again");
            }
        }
        while (await NextTickAsync(timer, stoppingToken));
    }

    /// <summary>
    /// Reads <c>FollowUps:ProposeDrafts</c> and <c>FollowUps:CheckEveryMinutes</c>. A value that cannot be read is
    /// reported: an unreadable switch counts as off, and an unreadable or out-of-range interval as the nearest one allowed.
    /// </summary>
    public static (bool ProposeDrafts, TimeSpan Every) ReadSettings(IConfiguration configuration, ILogger logger)
    {
        var proposeDrafts = true;
        var switchText = configuration["FollowUps:ProposeDrafts"];
        if (!string.IsNullOrWhiteSpace(switchText) && !bool.TryParse(switchText, out proposeDrafts))
        {
            logger.LogWarning("FollowUps:ProposeDrafts is \"{Value}\", which is neither true nor false; follow-up drafts are not proposed", switchText);
            proposeDrafts = false;
        }

        var minutes = DefaultMinutes;
        var minutesText = configuration["FollowUps:CheckEveryMinutes"];
        if (!string.IsNullOrWhiteSpace(minutesText) && !int.TryParse(minutesText, NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes))
        {
            logger.LogWarning("FollowUps:CheckEveryMinutes is \"{Value}\", which is not a whole number; {Default} minutes are used", minutesText, DefaultMinutes);
            minutes = DefaultMinutes;
        }
        else if (minutes is < FewestMinutes or > MostMinutes)
        {
            var allowed = Math.Clamp(minutes, FewestMinutes, MostMinutes);
            logger.LogWarning("FollowUps:CheckEveryMinutes is {Value}, outside {Fewest} to {Most}; {Allowed} minutes are used", minutes, FewestMinutes, MostMinutes, allowed);
            minutes = allowed;
        }

        return (proposeDrafts, TimeSpan.FromMinutes(minutes));
    }

    private static async Task<bool> NextTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
