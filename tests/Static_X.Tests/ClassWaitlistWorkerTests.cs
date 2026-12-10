using System.Threading.Channels;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistWorkerTests
{
    [Fact]
    public async Task EmptyOptIn_CompletesWithoutScopeDatabaseOrTimer()
    {
        var clock = new ControlledClock();
        using var worker = new ClassWaitlistWorker(new RejectScopes(), clock, new SafeLogger(), new ClassWaitlistReconciliationSettings([]));
        await worker.StartAsync(default);
        await worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(default);
        Assert.False(clock.Timers.Reader.TryRead(out _));
    }

    [Fact]
    public async Task RoundRobin_AdvancesGymsAndClassesAfterFailureAndNoOp_UsesFreshDisposedScopesAndWraps()
    {
        var state = new State();
        var clock = new ControlledClock();
        var logger = new SafeLogger();
        await using var provider = new ServiceCollection().AddSingleton(state).AddScoped<IClassWaitlistReconciler, ScopedReconciler>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var worker = new ClassWaitlistWorker(provider.GetRequiredService<IServiceScopeFactory>(), clock, logger,
            new ClassWaitlistReconciliationSettings([2, 1]));
        await worker.StartAsync(default);
        var visits = new List<ScopedReconciler>();
        for (var i = 0; i < 7; i++)
        {
            var visit = await state.Calls.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            var timer = await clock.Timers.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            visits.Add(visit);
            Assert.True(visit.Disposed);
            Assert.Equal(TimeSpan.FromSeconds(i is 0 or 6 ? 30 : 1), timer.DueTime);
            Assert.Equal(i % 2 + 1, visit.GymId);
            Assert.Equal(i < 2 || i == 6 ? null : i < 4 ? State.First : State.Second, visit.After);
            Assert.Equal(i < 4 || i == 6, visit.Written);
            if (i < 6) timer.Fire();
            else
            {
                await worker.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
                Assert.True(timer.Disposed);
            }
        }
        Assert.Equal(7, visits.Distinct().Count());
        Assert.Equal(2, logger.Messages.Count);
        Assert.All(logger.Messages, message =>
        {
            Assert.Contains("Retrying in 30 seconds", message);
            Assert.DoesNotContain("PRIVATE", message);
        });
        Assert.False(clock.Timers.Reader.TryRead(out _));
    }

    [Fact]
    public async Task StopDuringRead_CancelsAndDisposesScopeWithoutRetryOrLog()
    {
        var state = new State { Wait = true };
        var clock = new ControlledClock();
        var logger = new SafeLogger();
        await using var provider = new ServiceCollection().AddSingleton(state).AddScoped<IClassWaitlistReconciler, ScopedReconciler>()
            .BuildServiceProvider();
        using var worker = new ClassWaitlistWorker(provider.GetRequiredService<IServiceScopeFactory>(), clock, logger,
            new ClassWaitlistReconciliationSettings([1]));
        await worker.StartAsync(default);
        var call = await state.Calls.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(call.Token.CanBeCanceled);
        await worker.StopAsync(default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(call.Token.IsCancellationRequested);
        Assert.True(call.Disposed);
        Assert.False(call.Written);
        Assert.Empty(logger.Messages);
        Assert.False(clock.Timers.Reader.TryRead(out _));
    }

    [Fact]
    public void Allowlist_IsBoundedValidatedAndCopied()
    {
        var input = new[] { 2, 1, 2 };
        var settings = new ClassWaitlistReconciliationSettings(input);
        input[0] = 9;
        Assert.Equal(new[] { 1, 2 }, settings.GymIds);
        Assert.Throws<ArgumentException>(() => new ClassWaitlistReconciliationSettings([0]));
        Assert.Throws<ArgumentException>(() => new ClassWaitlistReconciliationSettings([-1]));
        Assert.Throws<ArgumentException>(() => new ClassWaitlistReconciliationSettings(Enumerable.Range(1, 257)));
    }

    private sealed class RejectScopes : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("No scope may be created without opt-in.");
    }

    private sealed class State
    {
        public static readonly Guid First = Guid.Parse("00000000-0000-0000-0000-000000000001");
        public static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        public bool Wait;
        public Channel<ScopedReconciler> Calls { get; } = Channel.CreateUnbounded<ScopedReconciler>();
    }

    private sealed class ScopedReconciler : IClassWaitlistReconciler, IAsyncDisposable
    {
        private readonly State state;
        public int GymId;
        public Guid? After;
        public bool Written;
        public bool Disposed;
        public CancellationToken Token;
        public ScopedReconciler(State state) { this.state = state; }
        public async Task<Guid?> ReadNextAsync(int gymId, Guid? afterClassId, CancellationToken cancellationToken)
        {
            GymId = gymId; After = afterClassId; Token = cancellationToken;
            state.Calls.Writer.TryWrite(this);
            if (state.Wait) await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return afterClassId is null ? State.First : afterClassId == State.First ? State.Second : null;
        }
        public Task<int> ReconcileAsync(int gymId, Guid classId, CancellationToken cancellationToken)
        {
            Written = true;
            Assert.Equal(GymId, gymId);
            Assert.Equal(After is null ? State.First : State.Second, classId);
            if (gymId == 1 && classId == State.First) throw new InvalidOperationException("PRIVATE database failure.");
            return Task.FromResult(gymId == 2 && classId == State.First ? 0 : 1);
        }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private sealed class SafeLogger : ILogger<ClassWaitlistWorker>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { Assert.Null(exception); Messages.Add(formatter(state, exception)); }
    }

    private sealed class ControlledClock : TimeProvider
    {
        public Channel<ControlledTimer> Timers { get; } = Channel.CreateUnbounded<ControlledTimer>();
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ControlledTimer(callback, state, dueTime);
            Timers.Writer.TryWrite(timer);
            return timer;
        }
    }

    private sealed class ControlledTimer : ITimer
    {
        private readonly TimerCallback callback;
        private readonly object? state;
        public TimeSpan DueTime { get; }
        public bool Disposed { get; private set; }
        public ControlledTimer(TimerCallback callback, object? state, TimeSpan dueTime)
        { this.callback = callback; this.state = state; DueTime = dueTime; }
        public void Fire() { if (!Disposed) callback(state); }
        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
        public void Dispose() { Disposed = true; }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
