# 00018 — BNCQ1014 and BNCQ1015, ClaudeForge's two build guards as rules

> Status: **approved 2026-12-08**. Supersedes nothing.

Bennewitz.Ninja.ClaudeForge holds two guards in its root `Directory.Build.targets`, each an inline
RoslynCodeTaskFactory task run after every build, and its draft `plans/00011` would have copied them into the
AgentForge repository it creates. Templates asked on 2026-12-08 whether CodeQuality would take them as rules instead,
and the developer decided the same day that it takes both, in this plan. ClaudeForge recorded that as its plan
00011's decision 8: it carries the hex guard into AgentForge as an xunit test and keeps both guards until a
CodeQuality release carries the rules.

Read here on 2026-12-08, at ClaudeForge `4554d397`:

- **`GuardRawHexInViewModels`** fails the build on a quoted `"#RGB"`, `"#RGBA"`, `"#RRGGBB"` or `"#AARRGGBB"` in a
  file named `*ViewModel.cs` or under a `ViewModels` folder, comments stripped by regex first. It was written after
  `SaveChangeEntryViewModel.KindBackground` shipped `#F57C00`, which gave its white glyph 2.70:1. ClaudeForge's
  `docs/UI-STYLE-GUIDE.md` states the rule it guards as "a view-model must not name a colour".
- **`GuardUnusedResxKeys`**, for a project with `Localization/Strings.resx`, fails the build on each key not written
  as `Strings.<Key>` in the project's `.cs` or `.axaml` files or the repository's `tests/`, comments stripped; and on
  `Strings.ResourceManager` or `typeof(Strings)` in the project's own source, since a key read by name is invisible
  to the first check. `Strings.Designer.cs` is ResXFileCodeGenerator's, marked
  `[GeneratedCode("System.Resources.Tools.StronglyTypedResourceBuilder", "4.0.0.0")]`. `src/ClaudeForge`'s neutral
  file has 900 keys and `src/ClaudeForge.AvaloniaUI`'s 93; AgentForge has no `.resx`.
- **Avalonia hands its markup to analyzers**, in 12.1.3, which this repository pins, and in 12.2.1, which ClaudeForge
  and AgentForge.AvaloniaUI.Shell build against: `AvaloniaBuildTasks.targets`' `_InjectAvaloniaAdditionalFiles`
  adds every `AvaloniaXaml` item, and the XAML-only `AvaloniaResource` items, to `AdditionalFiles`. WPF and MAUI do
  not. Compiled markup reaches the compiler as IL, so an `{x:Static loc:Strings.Key}` is visible to a rule only there.

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **Two rules, warnings on by default: `BNCQ1014`, "A view-model names no colour", and `BNCQ1015`, "Every string resource is read, and read by name"**. Neither has a `BNAQ` counterpart; both numbers are free in both families | Two guards, two concerns, two ids a consumer suppresses apart. ClaudeForge builds with warnings as errors, so a warning fails its build as its guards do |
| 2 | **`BNCQ1014`'s gate opens where the compilation may hold a view-model and references no test framework**, the list `BNCQ3003` reads. It may hold one where a syntax tree's path meets decision 3's file or folder test, `Compilation.GetSymbolsWithName` finds a type whose name ends in `ViewModel` or `ViewModelBase`, or it references `CommunityToolkit.Mvvm` or `ReactiveUI`, whose bases decision 3 names | Cheap, as every gate must be: paths, the declaration table and the references. The guard runs in every project, so the gate asks what decision 3 asks, not which framework is referenced; a view-model written on `INotifyPropertyChanged` in a project that references no UI framework is still checked. AgentForge.AvaloniaUI.Shell references Avalonia 12.2.1 and CommunityToolkit.Mvvm 8.4.2 |
| 3 | **A view-model is a type whose name ends in `ViewModel`, any type declared in a file named `*ViewModel.cs` or under a folder named `ViewModels`, or a type whose base chain reaches a class whose name ends in `ViewModel` or `ViewModelBase`, or one of the MVVM libraries' bases, `CommunityToolkit.Mvvm.ComponentModel`'s `ObservableObject`, `ObservableRecipient` and `ObservableValidator`, or `ReactiveUI.ReactiveObject`**, found by full name; the types nested in any of them included | The guard's two tests, by file, kept; the type's name added, since a rule sees types; and its bases, since a class named otherwise that derives from a view-model base is bound as one. The developer chose on 2026-12-08 to take both kinds of base. Measured by text on the same day: no class in decision 13's repositories escapes the name and file tests through a `*ViewModel` or `*ViewModelBase` base, and 3 in AgentForge.AvaloniaUI.Shell do through `ObservableObject`, `GroupTab`, `SharedScopeContext` and `StatusController`, none holding a colour |
| 4 | **A view-model names a colour by a string constant whose whole value is `#` and 3, 4, 6 or 8 hex digits**, in any spelling C# has: a literal, verbatim, raw, UTF-8, a `const`, or a constant interpolated string | The guard's pattern, read from the constant's value instead of the file's text, so a comment never counts and no regex strips one. A string that only contains a hex colour, such as a message, is not one |
| 5 | **It names one too by building a colour from numbers or a string, or by name, with a framework's colour types**: in Avalonia's `Avalonia.Media` and WPF's `System.Windows.Media`, `Color`'s constructors and its static methods that make a colour, `FromRgb`, `FromArgb` and their kin, and the members of `Colors` and `Brushes`; in MAUI, `Microsoft.Maui.Graphics.Color`'s constructors and static methods that make a colour, the members of `Microsoft.Maui.Graphics.Colors`, and the named brushes `Microsoft.Maui.Controls.Brush` holds. Each framework's exact members are read from its reference assemblies when step 2's tests are written | ClaudeForge's style guide forbids a view-model naming a colour, and `Color.FromRgb(0xF5, 0x7C, 0x00)` is `#F57C00` in another spelling, which the guard passes. A brush a view-model looks up from the theme's resources names no colour, and is not reported. Measured by text on 2026-12-08: no view-model file in decision 13's repositories holds either spelling today, so the widening costs them nothing |
| 6 | **Reported where written, naming the colour and the fix**: a token per theme variant, bound through a converter over what the view-model states. Nothing is reported in a file a tool wrote, through `GeneratedFiles` | The guard's message, without ClaudeForge's file names |
| 7 | **`BNCQ1015` reads every strongly-typed resource class the compilation declares**: a class marked `[GeneratedCode]` by either builder, `"System.Resources.Tools.StronglyTypedResourceBuilder"` or `"Microsoft.Build.Tasks.StronglyTypedResourceBuilder"`, with a static `ResourceManager` property of type `System.Resources.ResourceManager`. Its keys are its other static properties but `Culture`. The gate opens where `Compilation.GetSymbolsWithName("ResourceManager")` finds one, and no test framework is referenced | ResXFileCodeGenerator and its public twin write the first name, as ClaudeForge's `Strings.Designer.cs` shows. Measured here on 2026-12-08 with SDK 11.0: MSBuild's `GenerateResource`, given `StronglyTypedLanguage`, writes the second, version `15.1.0.0`, into the intermediate folder, with the generated header. So the rule finds every such class by what it is, whatever its name or folder, where the guard finds `Localization/Strings.resx` by path. The class's properties are the neutral file's keys, as the guard reads them |
| 8 | **A key is read where this compilation's code references its property outside its class**, `nameof` included, **or where a XAML additional file, `.axaml` or `.xaml`, names `<Class>.<Key>` outside an XML comment** | The guard's corpus, read semantically for C#, so a `using` alias or `global::` counts and a comment never does; and read as text for markup, which reaches no compiler as C#. In markup the class is matched by its name alone, as the guard matches it, so where two classes share a name, as ClaudeForge's two `Strings` do, one's key written in markup counts as a read of the other's key of that name: a dead key may be missed, and no live key is reported. The developer chose on 2026-12-08 to resolve the prefix only if a measurement found such a key. Measured by text the same day: ClaudeForge's two classes share no key name, and of the markup reads of either, 753 of the app's own and 98 of `ClaudeForge.AvaloniaUI`'s, every prefix resolves to the class's own namespace and none to the other's |
| 9 | **In a compilation that references WPF or MAUI and has no `.xaml` additional file, unused keys are not reported**; reads by name still are. Its section in `docs/codequality.md` gives the line that opts in, `<AdditionalFiles Include="@(Page)" />` for WPF and `<AdditionalFiles Include="@(MauiXaml)" />` for MAUI | Neither framework hands its markup to analyzers, so a key only markup reads would be reported unused, and deleted |
| 10 | **A read by name is reported**: outside the class, a reference to its `ResourceManager` property or a `typeof` of it, in a file no tool wrote. Unused keys are still reported beside it | The guard's tripwire: a key read by name is one the rule cannot see, and the developer is told where. Read semantically, a string or a comment that mentions either is not one |
| 11 | **An unused key is reported at its property in the designer file**, which a tool wrote; the rule reports there on purpose, naming the key and the class, and so overrides `ScopedAnalyzer.GeneratedCode` with `Analyze` and `ReportDiagnostics`. Decision 8's reads count in generated files too; decision 10's reads by name are reported only in a file no tool wrote, through `GeneratedFiles`. An unused key is suppressed by `[assembly: SuppressMessage]` with the property as its target, since the file is regenerated | The key's declaration is the one place the compiler can point at; the `.resx` is not an additional file. `ScopedAnalyzer`'s default, `None`, neither reads nor reports in generated code, so under it every unused key would go unreported in silence |
| 12 | **The rule reads one compilation.** A key that only a test project or another assembly reads is reported unused, and is suppressed by decision 11's attribute where that is meant | The developer's choice of 2026-12-08. The guard counts the repository's `tests/`, which no analyzer of the app's compilation sees, and a key only tests read ships unread. Measured by text on the same day: every one of ClaudeForge's 993 keys is read in its own project, so none is of that kind. Counting extra folders would need build files the package does not ship, and exempting public classes would leave ClaudeForge's both unchecked |
| 13 | **Both rules are proved on real code before they land**: each runs in scratch, injected as plan 00017 ran `BNCQ1013`, over ClaudeForge, the AgentForge projects, DiffView, AppKit, ScopedEditors and an app generated from Templates' `bbavalonia`, at commits recorded then. Where ClaudeForge's guards pass, `BNCQ1014` reports no hex string and `BNCQ1015` nothing but decision 12's keys, or each difference is explained; `BNCQ1014`'s findings under decision 5 are counted apart. A guard's failure planted in a scratch copy is reported by its rule | The guards pass on ClaudeForge today, so the rules must stay silent there except where a decision says otherwise, and must catch what the guards catch |
| 14 | **A mutation set for each rule**, `tests/CodeQuality.Tests/Mutations/bncq1014.json` and `bncq1015.json`, run with `mutate --swap src/CodeQuality/CodeQuality.csproj` | Each test must be shown to fail |

### Dismissed

- **The hex string alone.** It is the guard's spelling and not the style guide's rule; a colour built from numbers
  slips past it.
- **Every hex string in the compilation.** ClaudeForge measured some 275 in markup and C#, nearly all a theme's
  definitions or a converter's fallback; the guard is scoped to view-models for that reason.
- **Reporting every reference to a brush or colour type in a view-model.** A brush looked up from the theme names
  no colour.
- **Finding the resource class by `Localization/Strings.resx`.** A path is the guard's way of finding a class the
  compiler already knows.
- **Reading the `.resx` as an additional file.** A consumer would have to add it, and the class holds the same keys.
- **Exempting public resource classes.** ClaudeForge's are public and read by their own project, so the rule would
  check nothing there.
- **Counting a consumer's test folders**, named through an MSBuild property. The package ships the analyzer alone, and
  no key in the repositories measured needs it.
- **Ignoring base classes.** A class named otherwise that derives from a view-model base is bound as a view-model.
- **One id for both guards.** A view-model's colour and a dead string are different defects, suppressed apart.
- **A code fix.** Moving a colour into the theme, or deleting a key from every locale's file, is not a fix one line
  makes.

## Scope

**In:** both analyzers and their lines in `AnalyzerReleases.Unshipped.md`; their tests, with stand-in colour types
named as each framework's are, as plan 00013's fixtures stand in for Avalonia's; their mutation sets; their sections
and the regenerated table in `docs/codequality.md`; `PROGRESS.md`; the message to ClaudeForge and Templates with the
ids once this plan is approved, and with the release once it is out, whose text the developer approves.

**Out:** changing ClaudeForge or AgentForge, whose guards and copied test retire in a change of theirs that adopts the
release; keys a locale's file holds that the neutral file lacks; hex colours anywhere but a view-model; adding WPF's or
MAUI's markup to `AdditionalFiles` from the package; the release itself, which happens on the developer's word.

## Steps

Two pull requests. The approved plan's own commit comes first, before any implementation. The developer chose on
2026-12-08 to measure with the rules themselves rather than with analyzers written first in scratch: what text scans
and a scratch build could measure, decisions 3, 5, 7, 8 and 12 record.

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own; ClaudeForge and Templates are told the ids | The pull request's required checks pass |
| 2 | **The rules**: both analyzers, their release lines, tests, mutation sets, the docs and `PROGRESS.md`, a commit for each rule. Before the pull request merges, the built analyzers run in scratch over decision 13's repositories, at commits recorded then, and report: <ul><li>every `BNCQ1014` finding, by decision 4 or 5, and every view-model decision 3 finds that the guard's file test does not;</li><li>every `BNCQ1015` finding, by kind, and each unused key that a test project or another assembly reads;</li><li>that each Avalonia project's markup reaches the analyzer as additional files;</li><li>that ClaudeForge's build at the commit measured passes both guards, so their silence is a measurement and not an inference;</li><li>each guard's failure planted in a scratch copy of ClaudeForge, reported by its rule</li></ul> | **Tests:** for `BNCQ1014`, each spelling of decision 4 reported and a string holding a colour among other text not, each colour type and member of decision 5 for each framework, each test of decision 3 both ways, a theme lookup not reported, nothing in a file a tool wrote, the gate open for a hand-written view-model in a project with no framework or library, and inert in a project with nothing decision 3 could match and in a test project, beside a control in scope. For `BNCQ1015`, an unused key reported at its property in a file carrying the generated header, and silenced by an `[assembly: SuppressMessage]` that targets the property, a key read in C#, through an alias, by `nameof` and in a generated file, and in markup, each clean, and a key read only in a comment of either reported; a read by name through `ResourceManager` and `typeof` reported, and one mentioned in a string not; decision 9's case both ways; a class marked by either builder read, and one with no builder attribute not; inert without a resource class and in a test project. <br><br>**Mutation sets:** each kills as declared, within 30 minutes. <br><br>**Real code:** the counts recorded in `PROGRESS.md`, each difference from the guards explained. A finding a decision misjudges, or a decision a measurement refutes, is put to the developer before the pull request merges |

Each step updates `PROGRESS.md` in the same change. CodeQuality releases on the developer's word, after which
ClaudeForge and Templates are told the version, with text the developer approves.
