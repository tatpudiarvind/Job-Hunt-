using ArvindJobHunter.Application.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArvindJobHunter.Api.Tests;

/// <summary>The background check of the API host that has follow-up drafts proposed for reminders that are due.</summary>
public sealed class FollowUpProposalHostedServiceTests
{
    [Fact]
    public async Task ItChecksAtOnce_ThenEachTimeTheIntervalHasPassed_AndCarriesOnAfterACheckThatFailed()
    {
        var clock = new ManualClock();
        var logger = new ListLogger();
        var checks = 0;
        var checked_ = new SemaphoreSlim(0);
        Task Check(CancellationToken _)
        {
            var count = Interlocked.Increment(ref checks);
            checked_.Release();
            return count == 1 ? Task.FromException(new InvalidOperationException("applications.json could not be read.")) : Task.CompletedTask;
        }

        using var stop = new CancellationTokenSource();
        var running = FollowUpProposalHostedService.RunAsync(Check, TimeSpan.FromMinutes(60), clock, logger, stop.Token);

        Assert.True(await checked_.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error && entry.Exception?.Message == "applications.json could not be read.");
        clock.Advance(TimeSpan.FromMinutes(59));
        Assert.False(await checked_.WaitAsync(TimeSpan.FromMilliseconds(300)));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(await checked_.WaitAsync(TimeSpan.FromSeconds(5)));
        clock.Advance(TimeSpan.FromMinutes(60));
        Assert.True(await checked_.WaitAsync(TimeSpan.FromSeconds(5)));

        stop.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, checks);
    }

    [Theory]
    [InlineData(null, null, true, 60, false)]
    [InlineData("false", "30", false, 30, false)]
    [InlineData("TRUE", "2", true, 5, true)]
    [InlineData("true", "100000", true, 1440, true)]
    // A value that cannot be read is reported. The switch is then off: the user meant to change it.
    [InlineData("no", "hourly", false, 60, true)]
    public void TheSettings_AreReadWithinTheirLimits_AndAValueThatCannotBeReadIsReported(string? proposeDrafts, string? minutes, bool on, int expectedMinutes, bool warned)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FollowUps:ProposeDrafts"] = proposeDrafts,
            ["FollowUps:CheckEveryMinutes"] = minutes
        }).Build();
        var logger = new ListLogger();

        var (proposeDraftsRead, every) = FollowUpProposalHostedService.ReadSettings(configuration, logger);

        Assert.Equal((on, TimeSpan.FromMinutes(expectedMinutes)), (proposeDraftsRead, every));
        Assert.Equal(warned, logger.Entries.Any(entry => entry.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task SwitchedOff_ItChecksNothing()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["FollowUps:ProposeDrafts"] = "false" }).Build();
        using var service = new FollowUpProposalHostedService(new UnusableScopes(), configuration, NullLogger<FollowUpProposalHostedService>.Instance, new ManualClock());

        await service.StartAsync(CancellationToken.None);

        // Switched on, it would wait for the next tick of a clock that never moves.
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
        await service.StopAsync(CancellationToken.None);
    }

    /// <summary>A clock the test moves by hand; its timers fire when it is moved past their time.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private readonly List<ManualTimer> timers = [];
        private DateTimeOffset now = new(2026, 11, 30, 8, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() { lock (timers) return now; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            var due = new List<ManualTimer>();
            lock (timers)
            {
                now += by;
                foreach (var timer in timers)
                {
                    while (timer.Next is { } next && next <= now)
                    {
                        due.Add(timer);
                        timer.Next = timer.Period > TimeSpan.Zero ? next + timer.Period : null;
                    }
                }
            }

            foreach (var timer in due) timer.Fire();
        }

        private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
        {
            public DateTimeOffset? Next { get; set; }
            public TimeSpan Period { get; private set; }

            public void Fire() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock.timers)
                {
                    Next = dueTime == Timeout.InfiniteTimeSpan ? null : clock.now + dueTime;
                    Period = period == Timeout.InfiniteTimeSpan ? TimeSpan.Zero : period;
                    if (!clock.timers.Contains(this)) clock.timers.Add(this);
                }

                return true;
            }

            public void Dispose() { lock (clock.timers) clock.timers.Remove(this); }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class ListLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries) Entries.Add((logLevel, formatter(state, exception), exception));
        }
    }

    /// <summary>Scopes that fail when used: a check that would run reads data, and none may run.</summary>
    private sealed class UnusableScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException($"No {nameof(FollowUpProposalService)} may be asked for.");
    }
}
