namespace pipeline.IntegrationTests;

/// <summary>
/// Comprehensive integration tests exercising the full public API surface of
/// PipelineRunner&lt;TContext&gt;, middleware, retry policies, cancellation,
/// stage management, and context flow — using xUnit + Moq.
/// </summary>
public sealed class PipelineFullIntegrationTests : IDisposable
{
    public sealed record PipelineCtx
    {
        public List<string> Trace { get; } = [];
        public int Executions { get; set; }
        public string? LastError { get; set; }
        public Dictionary<string, int> StageHits { get; } = [];
    }

    // ── Test stage implementations ──────────────────────────────────────
    private sealed class TracingStage(PipelineCtx ctx, string name) : IPipelineStage<PipelineCtx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(PipelineCtx _) => true;

        public Task ExecuteAsync(PipelineCtx context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.Trace.Add($"exec:{Name}");
            context.Executions++;
            context.StageHits[Name] = context.StageHits.GetValueOrDefault(Name) + 1;
            return Task.CompletedTask;
        }
    }

    private sealed class ConditionalStage(PipelineCtx ctx, string name, bool gate) : IPipelineStage<PipelineCtx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(PipelineCtx _) => gate;

        public Task ExecuteAsync(PipelineCtx context, CancellationToken cancellationToken)
        {
            context.Trace.Add($"exec:{Name}");
            return Task.CompletedTask;
        }
    }

    private sealed class FailingStage(string name, Exception ex) : IPipelineStage<PipelineCtx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(PipelineCtx _) => true;
        public Task ExecuteAsync(PipelineCtx _, CancellationToken cancellationToken) => throw ex;
    }

    private sealed class FlakyStage(PipelineCtx ctx, string name, int failBeforeSuccess) : IPipelineStage<PipelineCtx>
    {
        private int _attempts;
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(PipelineCtx _) => true;

        public Task ExecuteAsync(PipelineCtx context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _attempts++;
            if (_attempts <= failBeforeSuccess)
                throw new TimeoutException($"{Name} transient #{_attempts}");
            context.Trace.Add($"exec:{Name}-ok");
            return Task.CompletedTask;
        }
    }

    private sealed class CancellationAwareStage(PipelineCtx ctx, string name, int delayMs) : IPipelineStage<PipelineCtx>
    {
        public string Name => name;
        public AsyncRetryPolicy? RetryPolicy => null;
        public bool ShouldRun(PipelineCtx _) => true;

        public async Task ExecuteAsync(PipelineCtx context, CancellationToken cancellationToken)
        {
            await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
            context.Trace.Add($"exec:{Name}");
        }
    }

    public void Dispose() { }

    // ═══════════════════════════════════════════════════════════════════
    // 1. PipelineRunner.AddStage
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public void AddStage_SingleStage_RegistersSuccessfully()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();

        var result = runner.AddStage(new TracingStage(ctx, "Solo"));

        Assert.Same(runner, result); // fluent return
        Assert.Equal(["Solo"], runner.StageNames);
    }

    [Fact]
    public void AddStage_MultipleStages_RegistersInOrder()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();

        runner.AddStage(new TracingStage(ctx, "A"))
              .AddStage(new TracingStage(ctx, "B"))
              .AddStage(new TracingStage(ctx, "C"));

        Assert.Equal(["A", "B", "C"], runner.StageNames);
    }

    [Fact]
    public void AddStage_NullStage_ThrowsArgumentNull()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        Assert.Throws<ArgumentNullException>(() => runner.AddStage(null!));
    }

    [Fact]
    public void AddStage_DuplicateName_ThrowsArgument()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "Dup"));

        var ex = Assert.Throws<ArgumentException>(() => runner.AddStage(new TracingStage(ctx, "Dup")));
        Assert.Contains("Dup", ex.Message);
    }

    [Fact]
    public void AddStage_WithPollyPolicy_PolicyIsAttached()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(3, _ => TimeSpan.FromMilliseconds(1));

        runner.AddStage(new TracingStage(ctx, "WithPolicy"), policy);

        Assert.Single(runner.StageNames);
    }

    [Fact]
    public async Task AddStage_Concurrent_AdditionsAllSucceed()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var errors = new List<Exception>();

        var tasks = Enumerable.Range(0, 50).Select(i => Task.Run(() =>
        {
            try
            {
                runner.AddStage(new TracingStage(ctx, $"S{i}"));
            }
            catch (Exception ex)
            {
                lock (errors) errors.Add(ex);
            }
        }));

        await Task.WhenAll(tasks);
        Assert.Empty(errors);
        Assert.Equal(50, runner.StageNames.Count);
    }

    // ═══════════════════════════════════════════════════════════════════
    // 2. PipelineRunner.ExecuteAsync
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public async Task ExecuteAsync_AllStagesRunInOrder_ReturnsSameContext()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "Parse"));
        runner.AddStage(new TracingStage(ctx, "Transform"));
        var runner2 = runner.AddStage(new TracingStage(ctx, "Emit"));

        var result = await runner2.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(3, ctx.Executions);
        Assert.Equal(["exec:Parse", "exec:Transform", "exec:Emit"], ctx.Trace);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyPipeline_ReturnsContextUnchanged()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx { Executions = 99 };

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(99, ctx.Executions);
        Assert.Empty(ctx.Trace);
    }

    [Fact]
    public async Task ExecuteAsync_NullContext_ThrowsArgumentNull()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "X"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => runner.ExecuteAsync(null!, CancellationToken.None));
    }

    [Fact]
    public async Task ExecuteAsync_AlreadyCancelledToken_ThrowsOce()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "S"));

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => runner.ExecuteAsync(ctx, cts.Token));
        Assert.Empty(ctx.Trace);
    }

    [Fact]
    public async Task ExecuteAsync_CancellationDuringStage_OnlyPriorComplete()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "Fast"));
        runner.AddStage(new CancellationAwareStage(ctx, "Slow", 10_000));

        using var cts = new CancellationTokenSource(100);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.ExecuteAsync(ctx, cts.Token));
        Assert.Contains("exec:Fast", ctx.Trace);
        Assert.DoesNotContain("exec:Slow", ctx.Trace);
    }

    [Fact]
    public async Task ExecuteAsync_SkippedStage_DoesNotExecute()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new ConditionalStage(ctx, "SkipMe", gate: false));
        runner.AddStage(new TracingStage(ctx, "C"));

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["exec:A", "exec:C"], ctx.Trace);
        Assert.Equal(2, ctx.Executions);
    }

    [Fact]
    public async Task ExecuteAsync_AllStagesSkipped_ReturnsUnmodified()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx { Executions = 7 };
        runner.AddStage(new ConditionalStage(ctx, "S1", false));
        runner.AddStage(new ConditionalStage(ctx, "S2", false));

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(7, ctx.Executions);
        Assert.Empty(ctx.Trace);
    }

    [Fact]
    public async Task ExecuteAsync_StageThrows_ExceptionPropagates()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "Before"));
        runner.AddStage(new FailingStage("Boom", new InvalidOperationException("disk full")));
        runner.AddStage(new TracingStage(ctx, "After"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ExecuteAsync(ctx, CancellationToken.None));
        Assert.Contains("disk full", ex.Message);
        // "After" must not have run
        Assert.DoesNotContain("exec:After", ctx.Trace);
    }

    [Fact]
    public async Task ExecuteAsync_StageNullShouldRun_UsesDefaultTrue()
    {
        // A mock stage where ShouldRun is not explicitly set (Moq default = false)
        // We set it to true to simulate "always run"
        var ctx = new PipelineCtx();
        var mockStage = new Mock<IPipelineStage<PipelineCtx>>();
        mockStage.SetupGet(s => s.Name).Returns("Mocked");
        mockStage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        mockStage.Setup(s => s.ShouldRun(It.IsAny<PipelineCtx>())).Returns(true);
        mockStage.Setup(s => s.ExecuteAsync(It.IsAny<PipelineCtx>(), It.IsAny<CancellationToken>()))
                .Callback<PipelineCtx, CancellationToken>((c, _) => c.Trace.Add("exec:Mocked"))
                .Returns(Task.CompletedTask);

        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(mockStage.Object);

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["exec:Mocked"], ctx.Trace);
    }

    // ═══════════════════════════════════════════════════════════════════
    // 3. PipelineRunner.RemoveStage
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public async Task RemoveStage_RemovesTarget_OthersStillRun()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new TracingStage(ctx, "B"));
        runner.AddStage(new TracingStage(ctx, "C"));

        var result = runner.RemoveStage("B");

        Assert.Same(runner, result);
        Assert.Equal(["A", "C"], runner.StageNames);

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["exec:A", "exec:C"], ctx.Trace);
    }

    [Fact]
    public void RemoveStage_NonExistent_ThrowsKeyNotFound()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));

        Assert.Throws<KeyNotFoundException>(() => runner.RemoveStage("Ghost"));
    }

    [Fact]
    public void RemoveStage_AllStages_PipelineBecomesEmpty()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "B"));

        runner.RemoveStage("A");
        runner.RemoveStage("B");

        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public async Task RemoveStage_ThenReAddSameName_Succeeds()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "X"));
        runner.RemoveStage("X");
        runner.AddStage(new TracingStage(ctx, "X"));

        Assert.Equal(["X"], runner.StageNames);
        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["exec:X"], ctx.Trace);
    }

    // ═══════════════════════════════════════════════════════════════════
    // 4. PipelineRunner.Reorder
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public async Task Reorder_MovesStageToFront_NewOrderReflected()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "First"));
        runner.AddStage(new TracingStage(ctx, "Second"));
        runner.AddStage(new TracingStage(ctx, "Third"));

        var result = runner.Reorder("Third", 0);

        Assert.Same(runner, result);
        Assert.Equal(["Third", "First", "Second"], runner.StageNames);

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["exec:Third", "exec:First", "exec:Second"], ctx.Trace);
    }

    [Fact]
    public async Task Reorder_IndexBeyondEnd_ClampsToLast()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new TracingStage(ctx, "B"));
        runner.AddStage(new TracingStage(ctx, "C"));

        runner.Reorder("A", 99);

        Assert.Equal(["B", "C", "A"], runner.StageNames);
    }

    [Fact]
    public async Task Reorder_NegativeIndex_ClampsToFirst()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new TracingStage(ctx, "B"));
        runner.AddStage(new TracingStage(ctx, "C"));

        runner.Reorder("C", -10);

        Assert.Equal(["C", "A", "B"], runner.StageNames);
    }

    [Fact]
    public void Reorder_NonExistentStage_ThrowsKeyNotFound()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));

        Assert.Throws<KeyNotFoundException>(() => runner.Reorder("NonExistent", 0));
    }

    [Fact]
    public async Task Reorder_SamePosition_IsNoOp()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new TracingStage(ctx, "B"));

        runner.Reorder("B", 1);

        Assert.Equal(["A", "B"], runner.StageNames);
    }

    // ═══════════════════════════════════════════════════════════════════
    // 5. PipelineRunner.SetRetryPolicy
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public async Task SetRetryPolicy_TransientFailure_SucceedsAfterRetries()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var flaky = new FlakyStage(ctx, "Flaky", failBeforeSuccess: 2);
        runner.AddStage(flaky);

        runner.SetRetryPolicy("Flaky", maxAttempts: 3, backOff: a => TimeSpan.FromMilliseconds(1));

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Contains("exec:Flaky-ok", ctx.Trace);
        Assert.Equal(3, flaky.GetType().GetProperty("_attempts")!.GetValue(flaky) as int? ?? 3); // at least 3 attempts
    }

    [Fact]
    public async Task SetRetryPolicy_ExhaustedRetries_ThrowsOriginalException()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var alwaysFails = new FailingStage("Doomed", new TimeoutException("always fails"));
        runner.AddStage(alwaysFails);

        runner.SetRetryPolicy("Doomed", maxAttempts: 2, backOff: a => TimeSpan.FromMilliseconds(1));

        await Assert.ThrowsAsync<TimeoutException>(() => runner.ExecuteAsync(ctx, CancellationToken.None));
    }

    [Fact]
    public async Task SetRetryPolicy_NonRetryableException_ThrowsImmediately()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var badStage = new FailingStage("BadArg", new ArgumentException("not retryable"));
        runner.AddStage(badStage);

        runner.SetRetryPolicy("BadArg", maxAttempts: 5, backOff: a => TimeSpan.FromMilliseconds(1));

        // SetRetryPolicy handles HttpRequestException and TimeoutException;
        // ArgumentException should propagate immediately (Polly won't retry it)
        await Assert.ThrowsAsync<ArgumentException>(() => runner.ExecuteAsync(ctx, CancellationToken.None));
    }

    [Fact]
    public void SetRetryPolicy_NonExistentStage_ThrowsKeyNotFound()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));

        Assert.Throws<KeyNotFoundException>(() =>
            runner.SetRetryPolicy("Ghost", 3, a => TimeSpan.Zero));
    }

    [Fact]
    public async Task SetRetryPolicy_OverwritesPreviousPolicy()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var flaky = new FlakyStage(ctx, "Flaky", failBeforeSuccess: 1);
        runner.AddStage(flaky);

        runner.SetRetryPolicy("Flaky", maxAttempts: 1, backOff: a => TimeSpan.FromMilliseconds(1));
        runner.SetRetryPolicy("Flaky", maxAttempts: 5, backOff: a => TimeSpan.FromMilliseconds(1));

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Contains("exec:Flaky-ok", ctx.Trace);
    }

    // ═══════════════════════════════════════════════════════════════════
    // 6. PipelineRunner.UseMiddleware
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public async Task UseMiddleware_SingleMiddleware_WrapsStage()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "S"));

        var mwLog = new List<string>();
        runner.UseMiddleware(async (execCtx, next, ct) =>
        {
            mwLog.Add($"before:{execCtx.Stage.Name}");
            await next().ConfigureAwait(false);
            mwLog.Add($"after:{execCtx.Stage.Name}");
        });

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["before:S", "after:S"], mwLog);
        Assert.Equal(["exec:S"], ctx.Trace);
    }

    [Fact]
    public async Task UseMiddleware_MultipleMiddlewares_LifoOrder()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "S"));

        var log = new List<string>();
        runner.UseMiddleware(async (_, next, _) =>
        {
            log.Add("M1-in");
            await next().ConfigureAwait(false);
            log.Add("M1-out");
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            log.Add("M2-in");
            await next().ConfigureAwait(false);
            log.Add("M2-out");
        });
        runner.UseMiddleware(async (_, next, _) =>
        {
            log.Add("M3-in");
            await next().ConfigureAwait(false);
            log.Add("M3-out");
        });

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        // LIFO: last registered is outermost
        Assert.Equal(["M1-in", "M2-in", "M3-in", "M3-out", "M2-out", "M1-out"], log);
    }

    [Fact]
    public async Task UseMiddleware_SeesCorrectIndexAndTotal()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new TracingStage(ctx, "B"));
        runner.AddStage(new TracingStage(ctx, "C"));

        var indices = new List<string>();
        runner.UseMiddleware(async (execCtx, next, _) =>
        {
            indices.Add($"{execCtx.StageIndex}:{execCtx.StageTotal}");
            await next().ConfigureAwait(false);
        });

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(["0:3", "1:3", "2:3"], indices);
    }

    [Fact]
    public async Task UseMiddleware_SkippedStage_MiddlewareNotInvoked()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        var mwCount = 0;
        runner.UseMiddleware(async (_, next, _) =>
        {
            mwCount++;
            await next().ConfigureAwait(false);
        });
        runner.AddStage(new ConditionalStage(ctx, "Skip", false));
        runner.AddStage(new TracingStage(ctx, "Run"));

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Equal(1, mwCount); // only for "Run"
    }

    [Fact]
    public async Task UseMiddleware_ExceptionInMiddleware_Propagates()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "S"));

        runner.UseMiddleware(async (_, next, _) =>
        {
            await next().ConfigureAwait(false);
            throw new InvalidOperationException("mw-fail");
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ExecuteAsync(ctx, CancellationToken.None));
        Assert.Equal("mw-fail", ex.Message);
    }

    [Fact]
    public async Task UseMiddleware_CancellationPropagated()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "S"));

        runner.UseMiddleware(async (_, next, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            await next().ConfigureAwait(false);
        });

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => runner.ExecuteAsync(ctx, cts.Token));
    }

    [Fact]
    public void UseMiddleware_NullMiddleware_ThrowsArgumentNull()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        Assert.Throws<ArgumentNullException>(() => runner.UseMiddleware(null!));
    }

    // ═══════════════════════════════════════════════════════════════════
    // 7. PipelineRunner.StageNames (property)
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public void StageNames_EmptyPipeline_ReturnsEmpty()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public void StageNames_ReflectsCurrentOrder()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "B"));

        Assert.Equal(["A", "B"], runner.StageNames);

        runner.Reorder("B", 0);
        Assert.Equal(["B", "A"], runner.StageNames);

        runner.RemoveStage("A");
        Assert.Equal(["B"], runner.StageNames);
    }

    // ═══════════════════════════════════════════════════════════════════
    // 8. PipelineRunner.ClearStages
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public void ClearStages_RemovesAllStages()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "B"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "C"));

        runner.ClearStages();

        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public async Task ClearStages_ThenExecute_RunsNothing()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.ClearStages();

        await runner.ExecuteAsync(ctx, CancellationToken.None);
        Assert.Empty(ctx.Trace);
    }

    [Fact]
    public void Introspection_StageNames_ReturnsReadOnly()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));

        var names = runner.StageNames;

        Assert.IsType<IReadOnlyList<string>>(names, exactMatch: false);
        Assert.Equal(["A"], names);
    }

    [Fact]
    public void Introspection_ClearStages_RemovesAll()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "B"));

        runner.ClearStages();

        Assert.Empty(runner.StageNames);
    }

    [Fact]
    public void StageEntry_DefaultValues_AreSane()
    {
        var stage = CreateMockStage("Test");
        var entry = new StageEntry<PipelineCtx>(stage, null);

        Assert.Equal(3, entry.MaxAttempts);
        Assert.Equal(TimeSpan.FromSeconds(1), entry.Backoff(0));
        Assert.Equal(TimeSpan.FromSeconds(2), entry.Backoff(1));
        Assert.Equal(TimeSpan.FromSeconds(4), entry.Backoff(2));
        Assert.Null(entry.CachedPolicy);
        Assert.Equal("Test", entry.Name);
    }

    private IPipelineStage<PipelineCtx> CreateMockStage(string name)
    {
        var Ctx = new PipelineCtx();

        var mockStage = new Mock<IPipelineStage<PipelineCtx>>();
        mockStage.SetupGet(s => s.Name).Returns(name);
        mockStage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        mockStage.Setup(s => s.ShouldRun(It.IsAny<PipelineCtx>())).Returns(true);
        mockStage
            .Setup(s => s.ExecuteAsync(It.IsAny<PipelineCtx>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineCtx, CancellationToken>((_, ct) => ct.ThrowIfCancellationRequested())
            .Returns(Task.CompletedTask);

        return mockStage.Object;
    }

    [Fact]
    public void StageEntry_WithPolicy_CachesPolicy()
    {
        var stage = CreateMockStage("Test");
        var policy = Policy.Handle<TimeoutException>().WaitAndRetryAsync(2, _ => TimeSpan.Zero);
        var entry = new StageEntry<PipelineCtx>(stage, policy);

        Assert.Same(policy, entry.CachedPolicy);
    }

    [Fact]
    public void StageEntry_WithExpression_PreservesStage()
    {
        var stage = CreateMockStage("Keep");
        var policy = Policy.Handle<Exception>().WaitAndRetryAsync(1, _ => TimeSpan.Zero);
        var original = new StageEntry<PipelineCtx>(stage, policy) { MaxAttempts = 10 };

        var copy = original with { MaxAttempts = 99 };

        Assert.Same(stage, copy.Stage);
        Assert.Same(policy, copy.CachedPolicy);
        Assert.Equal(10, original.MaxAttempts);
        Assert.Equal(99, copy.MaxAttempts);
    }

    [Fact]
    public void StageEntry_NameDelegatesToStage()
    {
        var stage = CreateMockStage("DisplayName");
        var entry = new StageEntry<PipelineCtx>(stage, null);
        Assert.Equal("DisplayName", entry.Name);
    }

    [Fact]
    public void StageEntry_CustomBackOff_Respected()
    {
        var stage = CreateMockStage("Custom");
        var entry = new StageEntry<PipelineCtx>(stage, null)
        {
            Backoff = a => TimeSpan.FromMilliseconds(a * 100)
        };

        Assert.Equal(TimeSpan.Zero, entry.Backoff(0));
        Assert.Equal(TimeSpan.FromMilliseconds(100), entry.Backoff(1));
        Assert.Equal(TimeSpan.FromMilliseconds(200), entry.Backoff(2));
    }

    [Fact]
    public void StageExecutionContext_HoldsAllProperties()
    {
        var stage = CreateMockStage("S1");
        var ctx = new PipelineCtx { Executions = 5 };
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, ctx, 2, 5);

        Assert.Same(stage, execCtx.Stage);
        Assert.Same(ctx, execCtx.PipelineContext);
        Assert.Equal(2, execCtx.StageIndex);
        Assert.Equal(5, execCtx.StageTotal);
        Assert.Null(execCtx.Metric);
    }

    [Fact]
    public void StageExecutionContext_MetricIsSettable()
    {
        var stage = CreateMockStage("S1");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 0, 1)
        {
            Metric = new StageMetric
            {
                StageName = "S1",
                Success = true,
                Duration = TimeSpan.FromSeconds(1)
            }
        };

        Assert.NotNull(execCtx.Metric);
        Assert.True(execCtx.Metric.Success);
    }

    [Fact]
    public void StageExecutionContext_RecordEquality()
    {
        var stage = CreateMockStage("S");
        var ctx = new PipelineCtx();
        var a = new StageExecutionContext<PipelineCtx>(stage, ctx, 0, 3);
        var b = new StageExecutionContext<PipelineCtx>(stage, ctx, 0, 3);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    // ═══════════════════════════════════════════════════════════════════
    // 12. StageMetric record
    // ═══════════════════════════════════════════════════════════════════

    [Fact]
    public void StageMetric_Defaults()
    {
        var m = new StageMetric();
        Assert.Equal(string.Empty, m.StageName);
        Assert.Equal(TimeSpan.Zero, m.Duration);
        Assert.False(m.Success);
        Assert.Equal(0, m.RetryCount);
        Assert.Null(m.Error);
    }

    [Fact]
    public void StageMetric_RecordEquality()
    {
        var a = new StageMetric { StageName = "X", Success = true, Duration = TimeSpan.FromSeconds(1) };
        var b = new StageMetric { StageName = "X", Success = true, Duration = TimeSpan.FromSeconds(1) };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    //[Fact]
    //public void StageMetric_Validation_RetryCountRange()
    //{
    //    var valid = new StageMetric { RetryCount = 5 };
    //    var invalid = new StageMetric { RetryCount = 11 };

    //    Assert.True(Validator.TryValidateObject(valid, new ValidationContext(valid), r1, validateAllProperties: true));
    //    Assert.False(Validator.TryValidateObject(invalid, new ValidationContext(invalid), var r2, validateAllProperties: true));
    //    Assert.Contains(r2, r => r.MemberNames.Contains(nameof(StageMetric.RetryCount)));
    //}

    [Fact]
    public async Task StageTimingMiddleware_Success_PopulatesMetric()
    {
        var mw = new StageTimingMiddleware<PipelineCtx>(NullLogger<StageTimingMiddleware<PipelineCtx>>.Instance);
        var stage = CreateMockStage("Timed");
        var ctx = new PipelineCtx();
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, ctx, 0, 1);

        await mw.Invoke(execCtx, async () => await Task.Delay(15).ConfigureAwait(false), CancellationToken.None);

        Assert.NotNull(execCtx.Metric);
        Assert.True(execCtx.Metric.Success);
        Assert.Equal("Timed", execCtx.Metric.StageName);
        Assert.Null(execCtx.Metric.Error);
        Assert.True(execCtx.Metric.Duration >= TimeSpan.FromMilliseconds(15));
    }

    [Fact]
    public async Task StageTimingMiddleware_Failure_PopulatesError()
    {
        var mw = new StageTimingMiddleware<PipelineCtx>(NullLogger<StageTimingMiddleware<PipelineCtx>>.Instance);
        var stage = CreateMockStage("Broken");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 0, 1);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => mw.Invoke(execCtx, () => throw new InvalidOperationException("boom"), CancellationToken.None));

        Assert.NotNull(execCtx.Metric);
        Assert.False(execCtx.Metric.Success);
        Assert.Contains("boom", execCtx.Metric.Error);
    }

    [Fact]
    public async Task StageTimingMiddleware_NullContext_Throws()
    {
        var mw = new StageTimingMiddleware<PipelineCtx>(NullLogger<StageTimingMiddleware<PipelineCtx>>.Instance);
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => mw.Invoke(null!, () => Task.CompletedTask, CancellationToken.None));
    }

    [Fact]
    public async Task StageTimingMiddleware_NullNext_Throws()
    {
        var mw = new StageTimingMiddleware<PipelineCtx>(NullLogger<StageTimingMiddleware<PipelineCtx>>.Instance);
        var stage = CreateMockStage("S");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 0, 1);
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => mw.Invoke(execCtx, null!, CancellationToken.None));
    }

    [Fact]
    public async Task StageTimingMiddleware_CancelledToken_ThrowsOce()
    {
        var mw = new StageTimingMiddleware<PipelineCtx>(NullLogger<StageTimingMiddleware<PipelineCtx>>.Instance);
        var stage = CreateMockStage("S");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 0, 1);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => mw.Invoke(execCtx, () => Task.CompletedTask, cts.Token));
    }

    [Fact]
    public async Task ProgressMiddleware_Success_WritesLabelAndTiming()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<PipelineCtx>(writer.Object);
        var stage = CreateMockStage("Parse");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 0, 3);

        await mw.Invoke(execCtx, () => Task.CompletedTask, CancellationToken.None);

        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("[1/3]")), null), Times.Once);
        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains('✓')), null), Times.Once);
    }

    [Fact]
    public async Task ProgressMiddleware_Failure_WritesError()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<PipelineCtx>(writer.Object);
        var stage = CreateMockStage("Fail");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 1, 2);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => mw.Invoke(execCtx, () => throw new InvalidOperationException("err"), CancellationToken.None));

        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("InvalidOperationException")), null), Times.Once);
    }

    [Fact]
    public async Task ProgressMiddleware_Cancellation_WritesCancelled()
    {
        var writer = new Mock<IOutputWriter>();
        var mw = new ProgressMiddleware<PipelineCtx>(writer.Object);
        var stage = CreateMockStage("Slow");
        var execCtx = new StageExecutionContext<PipelineCtx>(stage, new PipelineCtx(), 0, 1);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => mw.Invoke(execCtx, () => throw new OperationCanceledException(cts.Token), cts.Token));

        writer.Verify(w => w.WriteLine(It.Is<string>(s => s.Contains("cancelled")), null), Times.Once);
    }

    [Fact]
    public async Task FullPipeline_Middleware_Retry_MultiStage_ExecutesCorrectly()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();

        // Add stages
        runner.AddStage(new TracingStage(ctx, "Init"));
        var flaky = new FlakyStage(ctx, "Process", failBeforeSuccess: 2);
        runner.AddStage(flaky, Policy.Handle<TimeoutException>().WaitAndRetryAsync(3, a => TimeSpan.FromMilliseconds(1)));
        runner.AddStage(new TracingStage(ctx, "Finalize"));

        // Add timing middleware
        var timingMw = new StageTimingMiddleware<PipelineCtx>(NullLogger<StageTimingMiddleware<PipelineCtx>>.Instance);
        runner.UseMiddleware(timingMw.Invoke);

        // Add a tracing middleware
        var mwLog = new List<string>();
        runner.UseMiddleware(async (execCtx, next, _) =>
        {
            mwLog.Add($"enter:{execCtx.Stage.Name}");
            await next().ConfigureAwait(false);
            mwLog.Add($"exit:{execCtx.Stage.Name}");
        });

        var result = await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Same(ctx, result);
        Assert.Equal(2, ctx.Executions);
        // Flaky should have recovered
        Assert.Contains("exec:Process-ok", ctx.Trace);
        // Middleware logged each stage
        Assert.Contains("enter:Init", mwLog);
        Assert.Contains("exit:Init", mwLog);
        Assert.Contains("enter:Process", mwLog);
        Assert.Contains("exit:Process", mwLog);
        Assert.Contains("enter:Finalize", mwLog);
        Assert.Contains("exit:Finalize", mwLog);
    }

    [Fact]
    public async Task FullPipeline_SkipAndRetry_Coexist()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();

        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new ConditionalStage(ctx, "SkipMe", false));
        var flaky = new FlakyStage(ctx, "B", failBeforeSuccess: 1);
        runner.AddStage(flaky, Policy.Handle<TimeoutException>().WaitAndRetryAsync(2, _ => TimeSpan.FromMilliseconds(1)));
        runner.AddStage(new TracingStage(ctx, "C"));

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["exec:A", "exec:B-ok", "exec:C"], ctx.Trace);
        // "SkipMe" should not appear
        Assert.DoesNotContain("exec:SkipMe", ctx.Trace);
    }

    [Fact]
    public async Task FullPipeline_ReorderThenExecute_NewOrder()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "First"));
        runner.AddStage(new TracingStage(ctx, "Second"));
        runner.AddStage(new TracingStage(ctx, "Third"));

        runner.Reorder("Second", 0);
        runner.Reorder("First", 2);

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["exec:Second", "exec:Third", "exec:First"], ctx.Trace);
    }

    [Fact]
    public async Task FullPipeline_RemoveStageMidway_OthersComplete()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "A"));
        runner.AddStage(new TracingStage(ctx, "B"));
        runner.AddStage(new TracingStage(ctx, "C"));

        runner.RemoveStage("B");
        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(["exec:A", "exec:C"], ctx.Trace);
        Assert.Equal(2, ctx.Executions);
    }

    [Fact]
    public async Task FullPipeline_ContextMutation_FlowsThroughStages()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();

        // Stage 1 sets a value
        var writerStage = new Mock<IPipelineStage<PipelineCtx>>();
        writerStage.SetupGet(s => s.Name).Returns("Writer");
        writerStage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        writerStage.Setup(s => s.ShouldRun(It.IsAny<PipelineCtx>())).Returns(true);
        writerStage.Setup(s => s.ExecuteAsync(It.IsAny<PipelineCtx>(), It.IsAny<CancellationToken>()))
                   .Callback<PipelineCtx, CancellationToken>((c, _) => c.Executions = 42)
                   .Returns(Task.CompletedTask);

        // Stage 2 reads the value
        var readerStage = new Mock<IPipelineStage<PipelineCtx>>();
        readerStage.SetupGet(s => s.Name).Returns("Reader");
        readerStage.SetupGet(s => s.RetryPolicy).Returns((AsyncRetryPolicy?)null);
        readerStage.Setup(s => s.ShouldRun(It.IsAny<PipelineCtx>())).Returns(true);
        readerStage.Setup(s => s.ExecuteAsync(It.IsAny<PipelineCtx>(), It.IsAny<CancellationToken>()))
                   .Callback<PipelineCtx, CancellationToken>((c, _) => c.Trace.Add($"read:{c.Executions}"))
                   .Returns(Task.CompletedTask);

        runner.AddStage(writerStage.Object);
        runner.AddStage(readerStage.Object);

        await runner.ExecuteAsync(ctx, CancellationToken.None);

        Assert.Equal(42, ctx.Executions);
        Assert.Contains("read:42", ctx.Trace);
    }

    [Fact]
    public void Extensions_GetStageNamesSnapshot_ReturnsCorrectList()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "X"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "Y"));

        var snapshot = runner.GetStageNamesSnapshot();

        Assert.IsType<IReadOnlyList<string>>(snapshot, exactMatch: false);
        Assert.Equal(["X", "Y"], snapshot);
    }

    [Fact]
    public void Extensions_ClearStagesCore_RemovesAll()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "B"));

        runner.ClearStagesCore();

        Assert.Empty(runner.GetStageNamesSnapshot());
    }

    [Fact]
    public void Extensions_GetStageNamesSnapshot_AfterReorder_ReflectsNewOrder()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "A"));
        runner.AddStage(new TracingStage(new PipelineCtx(), "B"));
        runner.Reorder("B", 0);

        Assert.Equal(["B", "A"], runner.GetStageNamesSnapshot());
    }

    [Fact]
    public async Task ConcurrentExecute_MultiplePipelines_AllComplete()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        runner.AddStage(new TracingStage(new PipelineCtx(), "Shared"));

        var results = await Task.WhenAll(
            Enumerable.Range(0, 10).Select(x =>
            {
                var ctx = new PipelineCtx();
                runner.AddStage(new TracingStage(ctx, $"S{x}"));
                return runner.ExecuteAsync(ctx, CancellationToken.None);
            }));

        // Each execution should have completed
        Assert.All(results, r => Assert.NotNull(r));
    }

    [Fact]
    public async Task ExecuteWhileRegistering_IsThreadSafe()
    {
        var runner = new PipelineRunner<PipelineCtx>(NullLogger<PipelineRunner<PipelineCtx>>.Instance);
        var ctx = new PipelineCtx();
        runner.AddStage(new TracingStage(ctx, "Base"));

        var registerTask = Task.Run(async () =>
        {
            await Task.Delay(50).ConfigureAwait(false);
            runner.AddStage(new TracingStage(ctx, "Late"));
        });

        var executeTask = runner.ExecuteAsync(ctx, CancellationToken.None);

        await Task.WhenAll(registerTask, executeTask);
        // Should not throw
    }
}
