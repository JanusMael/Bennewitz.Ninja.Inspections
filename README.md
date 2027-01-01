# Bennewitz.Ninja.Inspections

Static analysis for .NET, read three ways: the XAML markup, the assembly that ships, and the source
as it is typed; and a fourth family, Testing, that proves the tests can fail. Each family has its own
packages, its own version line and its own releases.

| Family | Reads | Packages | Its README |
|---|---|---|---|
| XamlQuality | XAML markup, and the compiled controls it names | [`Bennewitz.Ninja.XamlQuality`](https://www.nuget.org/packages/Bennewitz.Ninja.XamlQuality), [`.ThemeAudit`](https://www.nuget.org/packages/Bennewitz.Ninja.XamlQuality.ThemeAudit), [`.ThemeRuntime`](https://www.nuget.org/packages/Bennewitz.Ninja.XamlQuality.ThemeRuntime) | [docs/xamlquality.md](docs/xamlquality.md) |
| AssemblyQuality | The shipped assembly, by reflection | [`Bennewitz.Ninja.AssemblyQuality`](https://www.nuget.org/packages/Bennewitz.Ninja.AssemblyQuality) | [docs/assemblyquality.md](docs/assemblyquality.md) |
| CodeQuality | The source, as a Roslyn analyzer | [`Bennewitz.Ninja.CodeQuality`](https://www.nuget.org/packages/Bennewitz.Ninja.CodeQuality) | [docs/codequality.md](docs/codequality.md) |
| Testing | The tests, by breaking what they guard | [`Bennewitz.Ninja.Testing.Mutate`](https://www.nuget.org/packages/Bennewitz.Ninja.Testing.Mutate) | [docs/testing.md](docs/testing.md) |

Each family's README is its packages' nuget.org page, and each analysis family's is its rules
catalog, every rule with its own section.

## XamlQuality

Accessibility names, theme-token discipline, resource keys a theme leaves undefined, contrast
floors, and the conventions a XAML codebase drifts away from silently. The rules read markup as
text or XML, so they work on WPF and MAUI XAML as well as Avalonia's, and nothing published
references Avalonia.

```bash
dotnet add package Bennewitz.Ninja.XamlQuality
```

The library's rules run under any test framework. `theme-audit`, the ThemeAudit dotnet tool, runs
the same analysis in CI and writes theme-compat dictionaries. ThemeRuntime ships as source files an
Avalonia test project compiles, to read the audit's answers against Avalonia's own resource lookup.

## AssemblyQuality

Rules for the shape a .NET assembly ships: cancellation tokens a caller can leave out, types that
leak into the public surface, forbidden references, shadowed namespaces, friend grants, and
references that no longer resolve. It reads the compiled output, the thing a consumer binds
against.

```bash
dotnet add package Bennewitz.Ninja.AssemblyQuality
```

Run it in a test project against the untrimmed build: the rules read by reflection and are not
trim-safe.

## CodeQuality

Roslyn analyzers for the source, reported at the line while it is typed. Three are the compile-time
counterparts of `BNAQ` rules and carry their numbers, so `BNCQ1004` finds what `BNAQ1004` would find
after the build. The others report what only the source shows: the System.Reactive calls,
callbacks and gates where one exception ends the process, vanishes or leaves a feature shut.

```bash
dotnet add package Bennewitz.Ninja.CodeQuality
```

A development dependency: it runs inside the compiler and ships nothing at run time. It needs a
compiler from Roslyn 4.14 on: Visual Studio 2022 17.14, or a .NET 9.0.3xx SDK or later.

## Testing

`mutate`, a dotnet tool for mutation testing: it plants each defect a committed set declares, one at
a time, in a git worktree of the checkout, which it never edits, and compares what failed with what
the set says should, the test that must fail and the words its failure carries, or a change that
must stay green. A set is held to every test its files declare, so a test nothing can break is named.

```bash
dotnet tool install Bennewitz.Ninja.Testing.Mutate
dotnet mutate --set tests/MyApp.Tests/Mutations/parser.json
```

## Every clean result says what it inspected

The XamlQuality and AssemblyQuality rules report and never assert: the consumer chooses the runner
and the severity. Each result also counts what the rule inspected, because a rule whose selector
stopped matching returns no findings and reads exactly like a clean codebase. Assert on both.

## Avalonia and drivable UI

Two guides live here alongside XamlQuality, each the only copy of itself:

- [docs/avalonia-gotchas.md](docs/avalonia-gotchas.md): measured Avalonia foot-guns, each a
  symptom, a cause and a fix.
- [docs/ai-drivable-ui.md](docs/ai-drivable-ui.md): how to build a desktop UI that an agent can
  drive and verify through its automation tree.

<!-- lessons-chart -->

```mermaid
flowchart LR
  l1["Drivable-UI guide<br/>9 sections"] --> l1a["List its sections<br/>180 tokens"] --> l1c["Read one section<br/>+1.4k"]
  l2["Avalonia gotchas<br/>198 lessons"] --> l2a["List its lessons<br/>8.3k tokens"] --> l2c["Read one lesson<br/>+550"]
  l3["Exception resilience<br/>73 lessons"] --> l3a["List its lessons<br/>2.4k tokens"] --> l3c["Read one lesson<br/>+340"]
  classDef low fill:#d8f0dc,stroke:#2f7d43,color:#000000
  classDef mid fill:#fdf0c4,stroke:#a77b00,color:#000000
  classDef high fill:#f9d5d0,stroke:#b03a2e,color:#000000
  classDef name fill:#ffffff,stroke:#555555,color:#000000
  class l1,l2,l3 name
  class l1a,l2c,l3c low
  class l1c,l3a mid
  class l2a high
```

Tokens each step adds to the context, a lesson's being the median one. Green is under 1,000, yellow under 5,000, red more.

<!-- /lessons-chart -->

The guide is also a Claude Code plugin:

```bash
claude plugin marketplace add JanusMael/Bennewitz.Ninja.Inspections
```

```bash
claude plugin install drivable-ui@xamlquality
```

## Exception resilience

[docs/exception-resilience.md](docs/exception-resilience.md): where one exception from ordinary
input silently kills a feature, vanishes, or ends the process, in plain .NET, System.Reactive and
DynamicData, each shape measured, with its fix. It also holds what C# or a .NET library does
unexpectedly with no exception at all, such as a timer that never fires.

## Releases

Each family releases alone, from a tag of its own: `xamlquality/vYYYY.Q.MMDD`,
`assemblyquality/vYYYY.Q.MMDD`, `codequality/vYYYY.Q.MMDD` or `testing/vYYYY.Q.MMDD`. The version is the tag's, and a
release publishes only that family's packages, to nuget.org through trusted publishing; no API key
exists in this repository. XamlQuality's releases before it was joined by the other two carry plain
`vYYYY.Q.MMDD` tags.

[docs/publishing.md](docs/publishing.md) is the runbook: the one-time setup, the preflight,
releasing, and checking the result against the feed.

## Contributing

[AGENTS.md](AGENTS.md) holds the invariants, the commands and the checklists, for people and agents
alike, and [PROGRESS.md](PROGRESS.md) the work in hand.

## Licence

MIT. See [LICENSE](LICENSE).
