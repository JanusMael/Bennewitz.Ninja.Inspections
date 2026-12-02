# 00015 — BNCQ3004 to BNCQ3006, headless isolation and the code it exposes

> Status: **approved 2026-12-01**. Supersedes 00012.

Plan 00012, approved on 2026-11-30, planned `BNCQ3004` from the checks ClaudeForge offered on 2026-11-16. Its step 2
measured the family's headless test assemblies the same day, and refuted its decision 5. That decision reported a
test under `PerAssembly` that is not `[AvaloniaFact]`. The family writes its headless tests as plain `[Fact]`s that
call `HeadlessUnitTestSession.Dispatch` themselves. Decision 5 would report all 59 green tests in
`ClaudeForge.Headless.Tests` and all 5 in `bbavalonia`'s `AppStem.Headless.Tests`. Narrowed to tests that do not
dispatch and use an Avalonia type, it reports 1 harmless test and misses the failure.

The failure is in the code the tests call, not in the tests. ClaudeForge's three tests broke under `PerAssembly`
because of two shapes in its app code:
- A branch that tests `Application.Current` against null to decide whether to run work inline or post it. With an
  application present, it posts to a dispatcher nobody pumps, and the work never runs.
- A converter that reads the application's theme. Called off the UI thread, it throws in `VerifyAccess`.

CodeQuality reads that code in the app's own compilation, where both shapes can be seen. The developer decided on
2026-11-30 to keep plan 00012's decisions 3 and 4, to remove decision 5, and to add a rule for each shape. Each
rule is enforced only where its stack is referenced.

Read at `origin/main` on 2026-11-30:

| Repository | Headless test assemblies, isolation stated | `Application.Current` decides inline or post | Converters reading the application's theme or resources |
|---|---|---|---|
| ClaudeForge | `ClaudeForge.Headless.Tests`, `PerAssembly` with a warm-up | `MainWindowViewModel.cs:3770` | `ChangeKindToBrushConverter`, `CommonActionKindToBrushConverter`, `ScopeToBrushConverter` |
| Templates' `bbavalonia` | `AppStem.Headless.Tests`, `PerAssembly` with a warm-up | none | none |
| DiffView | `AgentBaseline.Tests`, `DiffView.Avalonia.Tests`, none stated | none | none |
| AppServices | `AppServices.Tests`, `ScopedEditors.Tests`, none stated | none | `ScopedEditors`' `ScopeToBrushConverter`, through `BrushHelper` |
| Inspections | `XamlQuality.ThemeRuntime.Tests`, none stated | none | none |

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **Three rules, each a warning on by default, numbered from `BNCQ3001` after plan 00013's `BNCQ3003`:** <ul><li>`BNCQ3004`, "A headless test assembly does not state its isolation, or states `PerAssembly` with no warm-up";</li><li>`BNCQ3005`, "Whether an application exists decides whether work runs on the UI thread";</li><li>`BNCQ3006`, "A converter reads the application's theme or resources".</li></ul> | Each reads source, so none has a `BNAQ` counterpart. One id per shape, so a consumer can suppress one without the others |
| 2 | **Each rule is enforced only where its stack is in the build**, read from the compilation's references, which every `PackageReference` and project reference, direct or transitive, puts there: <ul><li>`BNCQ3004` where the compilation references the `Avalonia.Headless` assembly;</li><li>`BNCQ3005` and `BNCQ3006` where it references `Avalonia.Base`.</li></ul> A compilation without them registers nothing | The developer's rule of 2026-11-30: an Avalonia check runs only where Avalonia is referenced. A transitive reference counts, since a test project that references the app gets Avalonia through it, and the app's code runs there |
| 3 | **`BNCQ3004`: a headless test assembly that declares no `[assembly: AvaloniaTestIsolation(…)]` is reported.** A headless test assembly is one that declares `[assembly: AvaloniaTestApplication(…)]`, has a method carrying `[AvaloniaFact]` or `[AvaloniaTheory]`, or calls `HeadlessUnitTestSession.Dispatch`. The finding is on the `AvaloniaTestApplication` attribute, or else on the first such test or call. Either level satisfies it, and the message names both: `PerTest` where ordinary tests share the assembly, `PerAssembly` where every test runs through the session | Plan 00012's decision 3, its trigger widened to the plain `[Fact]` that dispatches, the family's way of writing a headless test |
| 4 | **`BNCQ3004`: under `PerAssembly`, an assembly with no warm-up is reported.** A warm-up is an `[assembly: AssemblyFixture(typeof(X))]` whose type `X` calls `HeadlessUnitTestSession.Dispatch`, in a method or constructor it declares or in a method the compilation declares that one of them calls. The rule follows that one level of calls, and not through an interface, a virtual method or a delegate. The finding is on the `AvaloniaTestIsolation` attribute | Plan 00012's decision 4, unchanged. Both of the family's `PerAssembly` warm-ups dispatch directly |
| 5 | **`BNCQ3005`: a condition that tests `Application.Current` against null, and chooses between running work where it is and passing it to `Dispatcher.UIThread`, is reported.** It covers `is null`, `is not null`, `== null`, `!= null` and `is { }`, in an `if`, a conditional expression or a `return` of one. One arm calls `Post`, `InvokeAsync`, `Invoke` or `RunJobs` on a dispatcher, and the other runs the work. The fix the message gives: decide by the thread, `Dispatcher.UIThread.CheckAccess()`, or take the dispatcher as a dependency a test can replace | The shape that broke two of ClaudeForge's tests. An application can exist with nobody pumping its dispatcher: under `PerAssembly`, in a test, or once its main loop has ended. A null-guarded read, `Application.Current?.PlatformSettings`, decides nothing and is not reported |
| 6 | **`BNCQ3006`: in a type that implements `IValueConverter` or `IMultiValueConverter`, a `Convert` or `ConvertBack` that reads, through `Application.Current`, the application's theme or resources is reported.** It covers `ActualThemeVariant`, `RequestedThemeVariant`, `Resources`, `Styles`, `TryGetResource` and `FindResource`, directly or in a method the compilation declares that it calls, one level deep. The fix the message gives: take the theme or the resource from the binding, as a `MultiBinding` value or a converter parameter, or resolve it in the view | The shape that broke ClaudeForge's third test: a converter called off the UI thread throws in `VerifyAccess`. A binding calls a converter on the UI thread, so in a running app it holds. The rule reports a converter that holds only while its caller is on the UI thread, which its own code cannot ensure. Step 2 measures which of these members throw off the UI thread at 12.1.3, and the list keeps only those |
| 7 | **Every rule is proved on real code before it lands**: in scratch, over ClaudeForge, DiffView, AppServices, an app of `bbavalonia`, and this repository, injected as plan 00014 ran `BNCQ1012`. The findings are the table above, or each difference is explained | The table is a reading by `git grep` and a scratch probe. These are the repositories whose builds the release turns red |
| 8 | **This repository states its choice in step 3's pull request**: `XamlQuality.ThemeRuntime.Tests` declares `PerTest`. It holds an ordinary `[Fact]` beside its 43 headless tests | The release would otherwise report this repository's own tests at its next sync |
| 9 | **A mutation set for each rule**, `tests/CodeQuality.Tests/Mutations/bncq3004.json`, `bncq3005.json` and `bncq3006.json`, run with `mutate --swap src/CodeQuality/CodeQuality.csproj` | Each test must be shown to fail |

### Dismissed

- **Plan 00012's decision 5, reporting a test under `PerAssembly` that does not run headless.** Step 2 refuted it.
  No attribute or call tells a harmless pure-logic test from one whose app code reads `Application.Current`, since
  that read is in another assembly, which the test's compilation sees only as metadata.
- **Requiring `PerAssembly`.** A mixed assembly breaks under it, as ClaudeForge's did.
- **Check (c), the guard and stress tests.** They are tests a consumer writes. The gotcha holds them.
- **Gating on a `PackageReference` item read from MSBuild.** The package would then ship build files that pass
  each project's package list to the compiler. The compilation's references already carry every package, direct and
  transitive, with nothing more to ship.
- **Every read of `Application.Current`.** Fourteen sites in the `src` of ClaudeForge, AppServices and DiffView read it, most null-guarded and
  harmless. Decisions 5 and 6 report the two shapes that broke.
- **NUnit's headless attributes.** No family repository uses Avalonia.Headless.NUnit.
- **A code fix for any of the three.** Each fix is a design choice: a level, a dispatcher dependency, where a theme
  comes from.

## Scope

**In:**
- the three analyzers and their lines in `AnalyzerReleases.Unshipped.md`;
- their tests, with test-only references to Avalonia, Avalonia.Headless and Avalonia.Headless.XUnit at the version
  this repository pins, and xunit.v3's `AssemblyFixtureAttribute`;
- their mutation sets;
- their sections and the regenerated table in `docs/codequality.md`;
- a line in each related `docs/avalonia-gotchas.md` entry naming the rule that now checks it;
- decision 8's attribute;
- `PROGRESS.md`;
- the message to Templates, AppServices, ClaudeForge and DiffView with the ids once this plan is approved, and with
  the release once it is out, whose text the developer approves.

**Out:**
- changing any other repository's code, which each does at the upgrade that brings the rules;
- the release itself, which happens on the developer's word.

## Steps

Three pull requests. The approved plan's own commit comes first, before any implementation.

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own | The pull request's required checks pass |
| 2 | **Measure, in scratch.** <ul><li>Plan 00012's probe, extended with decisions 5 and 6, runs over decision 7's repositories at commits recorded then. It reports, for each compilation, whether each gate opens, and each finding each rule would make.</li><li>A headless probe reads each member decision 6 lists from a thread that is not the UI thread, at 12.1.3, twice.</li></ul> | The counts recorded in `PROGRESS.md`, set against the table above, each difference explained. The members that throw are recorded, and decision 6's list is cut to them. A decision that a measurement refutes is put to the developer before step 3 |
| 3 | **The rules**: the three analyzers, their release lines, tests, mutation sets, the docs, decision 8's attribute and `PROGRESS.md` | **Tests, for each rule:** <ul><li>firing on its shape, each form of decision 3's trigger, decision 5's conditions and decision 6's members;</li><li>silent on the clean forms: a level stated, a warm-up directly or through a helper, a null-guarded read, a converter that takes the theme from its values;</li><li>a warm-up two helpers deep reported;</li><li>a suppressed finding silent;</li><li>inert where the compilation does not reference its stack, beside a control that does.</li></ul> **Mutation sets:** kill as declared, within 30 minutes each. <br><br>**Real code:** in scratch, the findings over decision 7's repositories are step 2's counts, and the analyzer reaches each repository's compiler |

Each step updates `PROGRESS.md` in the same change. CodeQuality releases on the developer's word.
