# 00012 — BNCQ3004, a headless test assembly states its isolation

> Status: **approved 2026-11-30**. Supersedes nothing.

On 2026-11-16 ClaudeForge's finder, through Templates, offered checks that prevent a headless test failing with
`VerifyAccess`. Under Avalonia.Headless's default `PerTest` isolation, every dispatch clears
`Dispatcher.UIThread` and rebuilds the application. A background thread that reads `UIThread` in that window then
owns it, and the test fails. Measured here on 2026-11-19 at 12.1.3: under `PerTest`, 1,989 to 1,998 of 2,000
dispatches failed. Two checks, (a) and (b), are static, and the developer decided on 2026-11-16 that they become a
rule by a plan of their own. The finder's two corrections the same day bound the fix. `PerAssembly` gives the whole
process one `Application`, which broke three ordinary tests sharing ClaudeForge's assembly. Without a dispatch
before any test, it fails every dispatch for good, 2,000 of 2,000. ClaudeForge's verdict: `PerAssembly`, in an
assembly whose tests all run headless, with a warm-up fixture, passed 4 runs of 4 on Windows, Linux and macOS.
`docs/avalonia-gotchas.md` holds both entries, landed in #148.

So the rule asks for a choice, not for `PerAssembly`, and holds a `PerAssembly` choice to the two conditions that
make it safe.

Read at `origin/main` on 2026-11-30, the family's headless test assemblies:

| Repository | Assembly | Isolation stated |
|---|---|---|
| ClaudeForge | `ClaudeForge.Headless.Tests` | `PerAssembly`, with a warm-up `AssemblyFixture` |
| Templates | `bbavalonia`'s `AppStem.Headless.Tests` | `PerAssembly`, with a warm-up `AssemblyFixture` |
| DiffView | `AgentBaseline.Tests`, `DiffView.Avalonia.Tests` | none |
| AppServices | `AppServices.Tests`, `ScopedEditors.Tests` | none |
| Inspections | `XamlQuality.ThemeRuntime.Tests` | none |

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **One rule, `BNCQ3004`, "A headless test assembly does not state its isolation, or states `PerAssembly` without what makes it safe", a warning on by default.** It has one id, with a message for each finding of decisions 3 to 5 | It is an Avalonia rule, numbered from `BNCQ3001`, and `BNCQ3003` is plan 00013's, by the developer's decision of 2026-11-19. It reads source, the attributes a compilation declares, so it has no `BNAQ` counterpart |
| 2 | **Its gate opens where the compilation can see `Avalonia.Headless.AvaloniaTestIsolationAttribute`**, and returns null otherwise | A compilation that cannot name the attribute can neither state a choice nor run headless tests, and registers nothing |
| 3 | **A headless test assembly that declares no `[assembly: AvaloniaTestIsolation(…)]` is reported.** A headless test assembly declares `[assembly: AvaloniaTestApplication(…)]`, or has a method carrying `Avalonia.Headless.XUnit`'s `[AvaloniaFact]` or `[AvaloniaTheory]`. The finding is on the `AvaloniaTestApplication` attribute, or else on the first such test. Either level satisfies it, and the message names both, with when each is safe | Check (a), in the form the corrections leave standing: `PerTest` stated is a choice, and requiring `PerAssembly` would break a mixed assembly such as ClaudeForge's was. Reported where the setup is written, so a `#pragma` or `[SuppressMessage]` can sit beside it |
| 4 | **Under `PerAssembly`, an assembly with no warm-up is reported.** A warm-up is an `[assembly: AssemblyFixture(typeof(X))]`, xUnit v3's, whose type `X` calls `HeadlessUnitTestSession.Dispatch` in a method or constructor it declares, `InitializeAsync` among them, or calls a method the compilation declares that calls it. The rule follows that one level of calls and no deeper; a call through an interface, a virtual method or a delegate is not followed. The finding is on the `AvaloniaTestIsolation` attribute | Check (b). Without the warm-up, `PerAssembly` is worse than the default: a read before the first dispatch owns `UIThread` for the rest of the process. One level of helpers, the developer's choice of 2026-11-30, takes a fixture that dispatches through a shared helper without reading every call chain |
| 5 | **Under `PerAssembly`, a test that does not run headless is reported**: a method carrying xUnit's `[Fact]` or `[Theory]`, or a subclass of either, that is not `[AvaloniaFact]` or `[AvaloniaTheory]`. One finding per method | The corrections' precondition: `PerAssembly` is safe only where every test runs through the session. An ordinary test beside it sees `Application.Current` set, as ClaudeForge's three did |
| 6 | **The rule is proved on real code before it lands**: it runs in scratch over ClaudeForge, DiffView, AppServices, an app of Templates' `bbavalonia`, and this repository, injected as plan 00014 ran `BNCQ1012`. Its findings are the table above: none where a warm-up and headless-only tests stand beside `PerAssembly`, one per assembly that states nothing, or the difference is explained | The table is a reading by `git grep`. The repositories it names are the ones whose builds the release turns red |
| 7 | **This repository states its choice in step 3's pull request.** `XamlQuality.ThemeRuntime.Tests` declares `PerTest`, since it holds an ordinary `[Fact]` beside its 43 headless tests, as ClaudeForge's assembly held ordinary tests | The release would otherwise report this repository's own tests at its next sync |
| 8 | **A mutation set of the rule's own, `tests/CodeQuality.Tests/Mutations/bncq3004.json`**, run with `mutate --swap src/CodeQuality/CodeQuality.csproj` | Each test must be shown to fail |

### Dismissed

- **Requiring `PerAssembly`**, (a)'s first form. A mixed assembly breaks under it, as ClaudeForge's did, and moving its
  headless tests to an assembly of their own is that repository's choice, not a rule's.
- **Check (c), the guard and stress tests.** They are tests a consumer writes, and the gotcha holds them. The rule
  cannot run them.
- **Judging the warm-up's body**: what `X` does after it dispatches, or whether it asserts the thread. The dispatch is
  what takes `UIThread` first. The assertion is the consumer's own guard.
- **NUnit's `[AvaloniaTest]` and `[SetUpFixture]`.** No family repository uses Avalonia.Headless.NUnit. A later plan
  adds it if one does.
- **An AssemblyQuality rule reading the built assembly's attributes.** The fix is typed in source, and CodeQuality
  already runs in every family repository that builds headless tests.
- **A code fix.** Which level to state is the choice the rule exists to make someone take.

## Scope

**In:**
- the analyzer and its line in `AnalyzerReleases.Unshipped.md`;
- its tests, with test-only references to Avalonia.Headless and Avalonia.Headless.XUnit at the version this
  repository pins, and xunit.v3's `AssemblyFixtureAttribute`;
- its mutation set;
- its section and the regenerated table in `docs/codequality.md`;
- decision 7's attribute;
- `PROGRESS.md`;
- the message to Templates, AppServices, ClaudeForge and DiffView with the id once this plan is approved, and with
  the release once it is out, whose text the developer approves.

**Out:**
- stating any other repository's choice, which each makes at the upgrade that brings the rule;
- the release itself, which happens on the developer's word.

## Steps

Three pull requests. The approved plan's own commit comes first, before any implementation.

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own | The pull request's required checks pass |
| 2 | **Measure, in scratch.** A scratch analyzer with decisions 3 to 5 runs over decision 6's repositories at commits recorded then. It reports, for each test assembly: whether it is a headless one; its isolation; its fixtures and whether one dispatches, directly or through a helper; and its tests by attribute | The counts recorded in `PROGRESS.md`, set against the table above, each difference explained. A decision that a measurement refutes is put to the developer before step 3 |
| 3 | **The rule**: the analyzer, its release line, tests, the mutation set, the docs, decision 7's attribute and `PROGRESS.md` | **Tests:** each trigger of decision 3, the attribute and each test attribute; each level stated, silent; `PerAssembly` with and without a warm-up, with a warm-up through a helper the compilation declares, with one two helpers deep, and with a fixture that does not dispatch; an ordinary `[Fact]` and `[Theory]`, and a subclass of one, beside `PerAssembly`; a suppressed finding silent; inert without Avalonia.Headless beside a control with it. <br><br>**Mutation set:** kills as declared, within 30 minutes. <br><br>**Real code:** in scratch, the findings over decision 6's repositories are step 2's counts, and the analyzer reaches each repository's compiler |

Each step updates `PROGRESS.md` in the same change. CodeQuality releases on the developer's word.
