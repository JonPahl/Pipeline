<div align="center" style="border-bottom: 4px double yellow; padding: 15px; border-radius: 4px;">
  <h1 style="font-size: 2.5em;font-weight:bold;">Pipeline</h1>
</div>

## Table of Contents

- [Overview](#overview)
- [Architecture](#architecture)
- [Pipeline Execution Flow](#pipeline-execution-flow)
- [Middleware Onion Model](#middleware-onion-model)
- [Class Diagram](#class-diagram)
- [Quick Start](#quick-start)
- [Defining a Pipeline Stage](#defining-a-pipeline-stage)
- [Middleware](#middleware)
- [Retry Policies](#retry-policies)
- [Dependency Injection](#dependency-injection)
- [Console Output](#console-output)
- [Project Structure](#project-structure)
- [C# 14 Features](#c-14-features)
- [Requirements](#requirements)
- [License](#license)

---

## Overview

**Pipeline** is a composable, stage-based execution engine that lets you model multi-step workflows (e.g. ETL, embedding, deployment) as an ordered sequence of typed stages. It provides:

| Capability | Detail |
|---|---|
| **Ordered execution** | Stages run sequentially; skip, remove, or reorder at runtime. |
| **Onion middleware** | Wrap any stage with timing, progress, exception-handling, or custom logic. |
| **Retry with Polly** | Per-stage `IAsyncPolicy` with configurable backoff. |
| **Thread-safe registration** | `System.Threading.Lock`-guarded stage list mutations. |
| **Structured metrics** | Per-stage `StageMetric` records aggregated on `PipelineContextBase`. |
| **DI-first** | Fluent `IServiceCollection.AddPipeline<T>()` registration. |
| **Spectre.Console** | Rich, styled terminal output behind the `IOutputWriter` abstraction. |

---

## Architecture

```mermaid
graph TB
    subgraph "Application Layer"
        APP[Your Application / Worker Service]
    end

    subgraph "Pipeline Core"
        IP[IPipeline&lt;T&gt;]
        BP[BasePipeline&lt;T&gt;<br/>(abstract)]
        PR[PipelineRunner&lt;T&gt;<br/>(sealed)]
        SE[StageEntry&lt;T&gt;]
    end

    subgraph "Stage Contract"
        IPS[IPipelineStage&lt;T&gt;]
        STAGE1[Stage 1]
        STAGE2[Stage 2]
        STAGEN[Stage N]
    end

    subgraph "Middleware Chain (Onion)"
        MW1[ProgressMiddleware]
        MW2[StageTimingMiddleware]
        MW3[ExceptionHandlingMiddleware]
        MWX[Custom Middleware]
    end

    subgraph "Infrastructure"
        PW[IOutputWriter<br/>/ ConsoleOutputWriter]
        POLLY[Polly IAsyncPolicy]
        MS[MetricStore / APM]
        SPEC[Spectre.Console<br/>AnsiConsole]
    end

    subgraph "Context & Metrics"
        PC[PipelineContextBase]
        SECTX[StageExecutionContext&lt;T&gt;]
        SM[StageMetric]
    end

    APP --> IP
    IP --> BP
    BP --> PR
    PR --> SE
    SE --> IPS
    IPS --> STAGE1
    IPS --> STAGE2
    IPS --> STAGEN

    PR --> MW1
    MW1 --> MW2
    MW2 --> MW3
    MW3 --> MWX
    MWX --> STAGE1

    MW1 --> PW
    PW --> SPEC
    SE --> POLLY
    PR --> PC
    PR --> SECTX
    SECTX --> SM
    PC --> MS
```

---

## Pipeline Execution Flow

```mermaid
sequenceDiagram
    autonumber
    participant Client
    participant Runner as PipelineRunner<T>
    participant Gate as Lock (mutual exclusion)
    participant MW as Middleware Chain
    participant Stage as IPipelineStage<T>
    participant Polly as IAsyncPolicy
    participant Console as IOutputWriter

    Client->>Runner: AddStage(stage)
    Runner->>Gate: lock(_gate)
    Gate-->>Runner: acquired
    Runner->>Runner: _stages.Add(StageEntry<T>)
    Runner-->>Gate: release
    Runner-->>Client: this (fluent)

    Client->>Runner: ExecuteAsync(context, ct)
    Runner->>Gate: lock(_gate)
    Gate-->>Runner: acquired
    Runner->>Runner: snapshot = [.._stages]
    Runner-->>Gate: release

    loop For each StageEntry in snapshot
        Runner->>Stage: ShouldRun(context)?
        alt Skip
            Runner->>Console: log "Skipping…"
        else Execute
            Runner->>Runner: new StageExecutionContext<T>(stage, ctx, i, total)

            opt Stage.RetryPolicy != null
                Runner->>Polly: ExecuteAsync(core)
            end

            Runner->>MW: Invoke(execCtx, core, ct)
            MW->>Console: Write progress label
            MW->>Stage: ExecuteAsync(context, ct)
            Stage-->>MW: completed
            MW->>Console: Write duration / status
            MW-->>Runner: OK / throw PipelineStageException
        end
    end

    Runner->>Console: log "Pipeline finished in {Total}"
    Runner-->>Client: context (enriched)
```

---

## Middleware Onion Model

Middlewares wrap the core stage execution in an **onion** (innermost = actual stage logic). Registration order is **outermost → innermost**:

```mermaid
graph LR
    subgraph "Registration Order (outer → inner)"
        A[1 · ProgressMiddleware]
        B[2 · StageTimingMiddleware]
        C[3 · ExceptionHandlingMiddleware]
        D[4 · Custom Middleware]
        E[Core: Stage.ExecuteAsync]
    end

    A --> B
    B --> C
    C --> D
    D --> E

    style E fill:#2d2d2d,color:#fff
    style A fill:#4a90d9,color:#fff
    style B fill:#7b61ff,color:#fff
    style C fill:#e74c3c,color:#fff
    style D fill:#f39c12,color:#fff
```

**Execution (onion peeling):**

```
ProgressMiddleware.Invoke
 └─► StageTimingMiddleware.Invoke
      └─► ExceptionHandlingMiddleware.Invoke
           └─► CustomMiddleware.Invoke
                └─► Stage.ExecuteAsync()   ← core
```

Each layer sees the **same** `StageExecutionContext<T>` and can mutate `context.Metric`.

---

## Class Diagram

```mermaid
classDiagram
    direction TB

    class IPipeline~T~ {
        <<interface>>
        +AddStage(IPipelineStage~T~, IAsyncPolicy?) IPipeline~T~
        +RemoveStage(string) IPipeline~T~
        +Reorder(string, int) IPipeline~T~
        +SetRetryPolicy(string, int, Func~int,TimeSpan~) IPipeline~T~
        +UseMiddleware(Func~...~) IPipeline~T~
        +ExecuteAsync(T, CancellationToken) Task~T~
    }

    class BasePipeline~T~ {
        <<abstract>>
        #Lock _gate
        #List~StageEntry~T~~ _stages
        #AddStage(...) IPipeline~T~
        #ExecuteAsync(T, CancellationToken) Task~T~
        #RemoveStage(string) IPipeline~T~
        #Reorder(string, int) IPipeline~T~
        +SetRetryPolicy(string, int, Func~int,TimeSpan~) IPipeline~T~
        #UseMiddleware(Func~...~) IPipeline~T~
    }

    class PipelineRunner~T~ {
        -ILogger _logger
        -List~Func~...~~ _middlewares
        +UseMiddleware(Func~...~) IPipeline~T~
        +UseTiming(StageTimingMiddleware~T~) IPipeline~T~
        +StageNames IReadOnlyList~string~
        +ClearStages() IPipeline~T~
        +ReplaceStage(string, IPipelineStage~T~, IAsyncPolicy?) IPipeline~T~
        -ExecuteStageWithMiddlewareAsync(...) Task
    }

    class IPipelineStage~T~ {
        <<interface>>
        +Name string
        +ShouldRun(T) bool
        +ExecuteAsync(T, CancellationToken) Task
        +RetryPolicy AsyncRetryPolicy?
    }

    class IPipelineMiddleware~T~ {
        <<interface>>
        +Invoke(StageExecutionContext~T~, Func~Task~, CancellationToken) Task
    }

    class StageEntry~T~ {
        +IPipelineStage~T~ Stage
        +Name string
        +MaxAttempts int
        +Backoff Func~int,TimeSpan~
        +CachedPolicy AsyncRetryPolicy?
    }

    class StageExecutionContext~T~ {
        +IPipelineStage~T~ Stage
        +T PipelineContext
        +int StageIndex
        +int StageTotal
        +StageMetric? Metric
    }

    class PipelineContextBase {
        <<abstract record>>
        +DateTimeOffset StartedAt
        +Dictionary~string,object?~ Diagnostics
        +List~StageMetric~ Metrics
    }

    class StageMetric {
        <<sealed record>>
        +string StageName
        +TimeSpan Duration
        +bool Success
        +int RetryCount
        +string? Error
    }

    class IOutputWriter {
        <<interface>>
        +Markup(string, Style?)
        +MarkupLine(string, Style?)
        +Write(string, Style?)
        +Write(IRenderable)
        +WriteLine()
        +WriteLine(string, Style?)
        +WriteRule()
        +WriteException(Exception)
    }

    class ConsoleOutputWriter {
        -CultureInfo _provider
        +Markup(string, Style?)
        +Write(string, Style?)
        +WriteLine(string, Style?)
        +WriteRule()
        +WriteException(Exception)
    }

    class PipelineStageException {
        +string StageName
        +PipelineStageException()
        +PipelineStageException(string?)
        +PipelineStageException(string?, Exception?)
    }

    IPipeline <|.. BasePipeline : implements
    BasePipeline <|-- PipelineRunner : extends
    PipelineRunner o-- StageEntry : manages
    StageEntry --> IPipelineStage : wraps
    PipelineRunner o-- StageExecutionContext : creates
    PipelineRunner o-- PipelineContextBase : processes
    StageExecutionContext --> StageMetric : populates
    StageMetric ..> PipelineContextBase : aggregated in
    IPipelineStage ..> PipelineStageException : may throw
    IOutputWriter <|.. ConsoleOutputWriter : implements
    IPipelineMiddleware <|.. "StageTimingMiddleware" : implements
    IPipelineMiddleware <|.. "ExceptionHandlingMiddleware" : implements
    IPipelineMiddleware <|.. "ProgressMiddleware" : implements
```

---

## Quick Start

### 1. Install / reference the project

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>14</LangVersion>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Spectre.Console" Version="1.0.*" />
    <PackageReference Include="Polly" Version="8.5.*" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="10.0.*" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" Version="10.0.*" />
  </ItemGroup>
</Project>
```

### 2. Define your context

```csharp
public sealed record EmbeddingContext : PipelineContextBase
{
    public IReadOnlyList<FileInfo> SourceFiles { get; init; } = [];
    public List<EmbeddingResult> Results { get; } = [];
}
```

### 3. Implement a stage

```csharp
public sealed class ParseStage(ILogger<ParseStage> logger) : IPipelineStage<EmbeddingContext>
{
    public string Name => "Parse source files";

    public bool ShouldRun(EmbeddingContext context)
        => context.SourceFiles is { Count: > 0 };

    public async Task ExecuteAsync(EmbeddingContext context, CancellationToken ct)
    {
        logger.LogInformation("Parsing {Count} files…", context.SourceFiles.Count);
        foreach (var file in context.SourceFiles)
        {
            ct.ThrowIfCancellationRequested();
            // … parse, embed, append to context.Results …
        }
    }

    public AsyncRetryPolicy? RetryPolicy => null;
}
```

### 4. Build & run

```csharp
// ── Standalone (no DI) ──────────────────────────────────────────
var runner = new PipelineRunner<EmbeddingContext>(logger)
    .UseTiming(new StageTimingMiddleware<EmbeddingContext>(logger))
    .UseMiddleware((ctx, next, ct) =>
        new ProgressMiddleware<EmbeddingContext>(new ConsoleOutputWriter())
            .Invoke(ctx, next, ct))
    .AddStage(new ParseStage(logger))
    .AddStage(new EmbedStage(embedder, logger));

var result = await runner.ExecuteAsync(new EmbeddingContext { /* … */ },
                                       cancellationToken: default);

// ── With DI ─────────────────────────────────────────────────────
var services = new ServiceCollection()
    .AddSingleton<ILogger, ConsoleLogger>()
    .AddLogging()
    .AddPipeline<EmbeddingContext>();          // registers runner + writer

var runner = services
    .BuildPipeline<EmbeddingContext>(r =>
    {
        r.AddStage(new ParseStage(r.GetRequiredService<ILogger<ParseStage>>()));
        r.AddStage(new EmbedStage(embedder, logger));
    });
```

---

## Defining a Pipeline Stage

Every stage implements `IPipelineStage<T>`:

| Member | Purpose |
|---|---|
| `string Name` | Human-readable label shown in logs / progress. |
| `bool ShouldRun(T context)` | Return `false` to **skip** this stage for the current run. |
| `Task ExecuteAsync(T, CancellationToken)` | Core work. |
| `AsyncRetryPolicy? RetryPolicy` | Optional Polly policy; `null` = no retry. |

> **Tip:** Keep `ExecuteAsync` idempotent so retries are safe.

---

## Middleware

### Built-in middlewares

| Middleware | Responsibility |
|---|---|
| `ProgressMiddleware<T>` | Prints `[i/N] StageName …` and a ✓/✗ status line with elapsed time. |
| `StageTimingMiddleware<T>` | Wraps with `Stopwatch`, writes `StageMetric` to `context.Metric`, logs at `Information`. |
| `ExceptionHandlingMiddleware<T>` | Catches non-cancellation exceptions, writes a `StageMetric` with `Success = false`, rethrows as `PipelineStageException`. |

### Adding a custom middleware

```csharp
public sealed class CorrelationIdMiddleware<TContext>(ILogger logger)
    where TContext : class
    : IPipelineMiddleware<TContext>
{
    public async Task Invoke(
        StageExecutionContext<TContext> context,
        Func<Task> next,
        CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString("N")[..8];
        logger.LogDebug("CorrelationId={Id} Stage={Name}", id, context.Stage.Name);
        await next().ConfigureAwait(false);
    }
}

// Register
runner.UseMiddleware((ctx, next, ct) =>
    new CorrelationIdMiddleware<TContext>(logger).Invoke(ctx, next, ct));
```

### Middleware ordering

`UseMiddleware` appends to the **inner** side of the onion. The *first* registered middleware is the **outermost** wrapper:

```csharp
runner
    .UseMiddleware(outermost)   // runs FIRST on entry, LAST on exit
    .UseMiddleware(innermost)   // runs LAST on entry, FIRST on exit
    ;
```

---

## Retry Policies

```csharp
using Polly;

var policy = Policy
    .Handle<HttpRequestException>()
    .Or<TimeoutException>()
    .WaitAndRetryAsync(
        maxAttempts: 5,
        backoff:    attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt))
    );

runner.AddStage(new UploadStage(client, logger), policy);
// – or –
runner.SetRetryPolicy("Upload", 5, i => TimeSpan.FromSeconds(2 * (double)i));
```

`StageEntry.CachedPolicy` is built once via `SetRetryPolicy` and reused across executions, avoiding per-request Polly allocation.

---

## Dependency Injection

```csharp
services.AddPipeline<EmbeddingContext>();
```

Registers:

| Service | Lifetime |
|---|---|
| `IOutputWriter` → `ConsoleOutputWriter` | Singleton |
| `IPipeline<EmbeddingContext>` → `PipelineRunner<EmbeddingContext>` | Singleton |

The `BuildPipeline<T>` convenience overload resolves a scoped `ServiceProvider`, wires the timing + progress middlewares, and returns a ready-to-configure `PipelineRunner<T>`.

---

## Console Output

All terminal I/O flows through `IOutputWriter`, backed by **Spectre.Console** (`AnsiConsole`). The `ConsoleOutputWriter` implementation:

* Accepts a `CultureInfo` (defaults to `InvariantCulture`) for consistent number formatting.
* Null-safes every `Style?` parameter via the C# 14 **extension member** on `Style?`:

```csharp
// C# 14 – Extension Members (no static class boilerplate)
extension(Style? style)
{
    public Style EnsureValidStyle() => style ?? Style.Plain;
}
```

Call sites read naturally:

```csharp
AnsiConsole.Write(provider: _provider, text, style.EnsureValidStyle());
```

Supported render calls: `Markup`, `MarkupLine`, `Write` (string / `IRenderable`), `WriteLine`, `WriteRule`, `WriteException`.

---

## Project Structure

```
Pipeline/
├── Core/
│   ├── IPipeline.cs
│   ├── IPipelineStage.cs
│   ├── IPipelineMiddleware.cs
│   ├── BasePipeline.cs
│   └── PipelineRunner.cs
├── Staging/
│   ├── StageEntry.cs
│   └── StageExecutionContext.cs
├── Context/
│   ├── PipelineContextBase.cs
│   └── StageMetric.cs
├── Middleware/
│   ├── StageTimingMiddleware.cs
│   ├── ExceptionHandlingMiddleware.cs
│   └── ProgressMiddleware.cs
├── Output/
│   ├── IOutputWriter.cs
│   ├── ConsoleOutputWriter.cs
│   └── StylesExtensions.cs
├── Exceptions/
│   └── PipelineStageException.cs
├── DependencyInjection/
│   └── ServiceCollectionExtensions.cs
├── .editorconfig
└── Pipeline.csproj
```

---

## C# 14 Features

The codebase exercises several **C# 14 / .NET 10** features:

| Feature | Where |
|---|---|
| **Extension Members** (`extension(Style? style)`) | `StylesExtensions.cs` – eliminates the static-class wrapper for `EnsureValidStyle`. |
| **Primary constructors** | `PipelineRunner<T>(ILogger logger)`, all middleware classes. |
| **Collection expressions** | `private readonly List<StageEntry<T>> _stages = [];` |
| **`System.Threading.Lock`** | Replaces `object` + `lock` for the mutual-exclusion gate. |
| **File-scoped namespaces** | All `.cs` files. |
| **`ArgumentNullException.ThrowIfNull`** | Guard clauses in middleware. |
| **`[Serializable]` + `[Range]`** | `PipelineStageException`, `StageMetric`. |
| **Records** (`sealed record`) | `StageEntry`, `StageExecutionContext`, `PipelineContextBase`, `StageMetric`. |
| **Lambda parameter modifiers** (`ref`, `in`, `out`) | Available for high-throughput stage delegates where applicable. |

---

## Requirements

| Dependency | Version |
|---|---|
| .NET SDK | 10.0+ |
| C# | 14 |
| Spectre.Console | 1.0+ |
| Polly | 8.5+ |
| Microsoft.Extensions.DependencyInjection | 10.0+ |
| Microsoft.Extensions.Logging.Abstractions | 10.0+ |
| Visual Studio | 2026 (17.15+) |

---

## License

[MIT](LICENSE) © 2026
