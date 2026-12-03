# 00013 — BNCQ1011 and BNCQ3003, resource keys checked in source

> Status: **approved 2026-12-03**. Supersedes nothing.

Plan 00011, approved on 2026-11-19, gave AssemblyQuality `BNAQ1011` and `BNAQ1010`'s key option, which read the
shipped assembly. Its decision 13 numbered this plan, and its scope left two compile-time analyzers to it:
- `BNCQ1011`, `BNAQ1011`'s counterpart, which checks each argument a marked parameter is given;
- `BNCQ3003`, which reports an Avalonia resource lookup whose key does not come from a marked parameter.

A helper marks its key parameter with `Bennewitz.Ninja.ResourceKeyAttribute`, naming the class whose `const string`
fields are its keys. The consumer declares the attribute, and the rules find it by its full name. The assembly rules
run in a consumer's tests, after a build. These analyzers report while the code is written, and read the source,
which still shows what IL has lost.

The developer decided on 2026-12-03:
- `BNCQ1011` reports a literal that equals a key;
- the check that every key is passed somewhere stays with `BNAQ1011`;
- `BNCQ3003` runs wherever Avalonia is referenced, so that every lookup goes through a marked helper;
- `BNCQ3003` leaves test projects alone, since a test that asserts a theme looks its key up on purpose.

Read at `origin/main` on 2026-12-03, outside test projects:

| Repository | Marked parameters | Calls to one | Resource lookups | Of them, keyed by a marked parameter |
|---|---|---|---|---|
| AppKit, `AppServices.AvaloniaUI` | `DialogColors.Brush`'s `key`, of `DialogColors` | 11: 8 name a `DialogColors` field, and 3 pass a parameter (`colour` twice, `fill` once) | 1, `new DynamicResourceExtension(key)` in `DialogColors.Brush` | 1 |
| AppKit, `ScopedEditors.AvaloniaUI` | none | none | 4: `BrushHelper` 3, `ScopeToBrushConverter` 1 | 0 |
| ClaudeForge | none | none | 4: `MarkdownBodyView` 1, and 3 converters | 0 |
| DiffView | none | none | 2: `DiffPanePresenter` 1, `DiffBrushes` 1 | 0 |
| Templates' `bbavalonia` | none | none | none | — |
| Inspections | none | none | 2, in `tools/probe`; `XamlQuality.ThemeRuntime`'s one is compiled only in test projects | 0 |

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **Two rules, each a warning on by default:** <ul><li>`BNCQ1011`, "A key given to a marked parameter is not one of its key class's constants", the number of its counterpart, `BNAQ1011`;</li><li>`BNCQ3003`, "An Avalonia resource lookup's key does not come from a marked parameter", the number plan 00011 gave it, among the rules about Avalonia.</li></ul> | One id per defect, so a consumer can suppress one without the other |
| 2 | **Each rule is enforced only where it can apply**, read from the compilation: <ul><li>`BNCQ1011` where the compilation can name `Bennewitz.Ninja.ResourceKeyAttribute`, declared in it or in an assembly it references;</li><li>`BNCQ3003` where it references `Avalonia.Base` and no test framework: none of `xunit.core`, `xunit.v3.core`, `nunit.framework` or `Microsoft.VisualStudio.TestPlatform.TestFramework`.</li></ul> A compilation outside registers nothing | The attribute is the consumer's opt-in to `BNCQ1011`. `BNCQ3003` follows the developer's rule of 2026-11-30, that an Avalonia check runs where Avalonia is referenced, and the decision of 2026-12-03 that every lookup in app code goes through a marked helper. A test project is left out by that decision: DiffView's `ThemeResolutionTests` looks up `"SemiBlue5Color"` to assert that a theme loaded, and a literal is the point of it |
| 3 | **`BNCQ1011`: every value an argument to a marked parameter can take must be a constant of the key class, named.** A value is followed through locals, conditional expressions, `??`, switch expressions, and through a parameter to every caller in the compilation, to a depth of eight, as `KeyFlow` follows it in IL. A path ends clean at a reference to one of the key class's `const string` fields, or at a parameter carrying the same mark, whose own callers are checked. Anything else is a finding at the argument, saying why: a literal, a constant of another class, a field that is not `const`, a call's result, an interpolated or concatenated string, a lambda's parameter, and the parameter of a method visible outside its assembly, one that overrides or implements another, or one made into a delegate. A marked method made into a delegate is reported too, since no call shows its keys | The rules agree on what can be followed. ⚠ **This rule is stricter than `BNAQ1011` on a literal, by the developer's decision.** A `const` is compiled into each use, so IL cannot tell `"Dialog.Accent"` from `DialogColors.Accent`, and `BNAQ1011` passes a literal that equals a key. Source can tell, and the attribute exists so that a renamed key stays true, which a literal does not |
| 4 | **`BNCQ1011` does not check that every constant is given to some marked parameter.** That half stays with `BNAQ1011` | A compilation sees its own calls only. A key class's constants may be passed from a test project or from another project through a friend grant, so a check here would report a constant that is used |
| 5 | **`BNCQ3003`: a resource lookup whose key does not trace, by decision 3's following, to a parameter carrying the attribute is reported, at the key argument.** The lookups are `TryGetResource` on any type that implements `IResourceNode`, the `FindResource`, `TryFindResource` and `GetResourceObservable` extensions, and constructing `DynamicResourceExtension` or `StaticResourceExtension` with a key. A literal, a field or a computed key is reported inside a marked method as anywhere else, and so is every lookup in a compilation that cannot name the attribute. Adding a resource to a dictionary is not a lookup and is not read. Code a tool generated, by its file's name or its `<auto-generated/>` header, is not read | `BNAQ1010`'s key option, decided at compile time. The message gives the fix: route the lookup through a helper whose key parameter is marked, declaring the attribute once in the lowest project that needs it, as `BNAQ1011`'s section shows. Step 2 measures which of these members exist at the pinned Avalonia, and the list keeps only those. `XamlQuality.ThemeRuntime`'s files, which an adopter's test project compiles, start with `<auto-generated/>` |
| 6 | **Bodies are read without a semantic model of the rule's own.** Each rule records the calls and conversions of every body through an operation-block action, and follows keys at the compilation's end | RS1030, as `BNCQ3004` and `BNCQ3006` do. Following a parameter to its callers needs every body of the compilation |
| 7 | **Both rules are proved on real code before they land**, in scratch, injected as plan 00015 ran its rules: <ul><li>over the table's repositories, test projects included, at commits recorded then;</li><li>over a scratch copy of AppKit in which `BrushHelper`'s three methods are marked with a scratch key class holding the values its literals spell, as plan 00011's step 2 marked them.</li></ul> The findings are the table below, or each difference is explained | The marked copy shows each rule firing and passing on real code, and where `BNCQ1011` is stricter than `BNAQ1011`, as plan 00011 measured `BNAQ1011` on the same copy |
| 8 | **This repository settles its own findings in step 3's pull request**: the probe's two lookups, which measure what Avalonia finds for a key a case names, are suppressed where they stand, with that reason | The release would otherwise turn this repository's build red at its next sync, as plan 00015's decision 8 settled `BNCQ3004` |
| 9 | **A mutation set for each rule**, `tests/CodeQuality.Tests/Mutations/bncq1011.json` and `bncq3003.json`, run with `mutate --swap src/CodeQuality/CodeQuality.csproj` | Each test must be shown to fail |

What the rules are expected to report:

| Compilation | `BNCQ1011` | `BNCQ3003` |
|---|---|---|
| `AppServices.AvaloniaUI` | none, if every caller behind the three pass-through calls names a `DialogColors` field; step 2 says | none: its one lookup takes its key from the marked parameter |
| `ScopedEditors.AvaloniaUI`, as it is | none: it calls no marked helper | 4 |
| `ScopedEditors.AvaloniaUI`, marked in scratch | `KeyFor(severity)`'s computed key, and each literal that spells a key, which `BNAQ1011` passes | `ScopeToBrushConverter`'s lookup, and any of `BrushHelper`'s whose key is not its marked parameter's |
| ClaudeForge | inert | 4 |
| DiffView | inert | 2; its test projects none |
| `bbavalonia` | inert | none |
| Inspections | inert | 2, in `tools/probe`, suppressed by decision 8 |

### Dismissed

- **Passing a literal that equals a key, as `BNAQ1011` does.** That is a limit of IL, and source does not have it.
  Copying it would let a rename break a call that the rule had passed.
- **Checking at compile time that every constant is passed somewhere.** Decision 4 gives the reason.
- **Running `BNCQ3003` only in a project that marks a parameter.** The developer chose that every lookup in an
  Avalonia project goes through a marked helper, not only the lookups of projects that have chosen one.
- **Reporting lookups in test projects.** A test that asserts a theme key needs the literal.
- **Shipping the attribute in the package.** An analyzer package is a development dependency and gives the consumer no
  runtime type. `BNAQ1011`'s section already tells a consumer to declare it once.
- **A code fix.** A key that is not a constant needs one added to the key class, and naming it is the developer's
  choice; a lookup needs a helper, and where it lives is the developer's choice too.

## Scope

**In:**
- the two analyzers, the following they share, and their lines in `AnalyzerReleases.Unshipped.md`;
- their tests, with test-only references to Avalonia at the version this repository pins, and the attribute declared
  in each test's source;
- their mutation sets;
- their sections and the regenerated table in `docs/codequality.md`;
- in `docs/assemblyquality.md`, a line in `BNAQ1011`'s section naming `BNCQ1011`, replacing "It has no source-side
  counterpart yet", and one in `BNAQ1010`'s key option naming `BNCQ3003`;
- decision 8's suppressions;
- `PROGRESS.md`;
- the message to Templates, AppKit, ClaudeForge and DiffView with the ids and each repository's expected findings
  once this plan is approved, and with the release once it is out, whose text the developer approves.

**Out:**
- marking any helper, or routing any lookup, in another repository, which each does at the upgrade that brings the
  rules;
- the attribute's declaration, which stays the consumer's;
- the release, which happens on the developer's word.

## Steps

Three pull requests. The approved plan's own commit comes first, before any implementation.

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own | The pull request's required checks pass |
| 2 | **Measure, in scratch.** <ul><li>Decision 5's members are read from Avalonia's reference assemblies at the pinned version: which exist, on which types, and which parameter is the key.</li><li>Decision 2's test frameworks are read from the test projects of decision 7's repositories: each references one of the listed assemblies.</li><li>A probe runs the following of decision 3 and the lookups of decision 5 over decision 7's compilations, at commits recorded then, and lists each call to a marked parameter and each lookup, with every value its key takes.</li></ul> | The counts recorded in `PROGRESS.md`, set against the table above, each difference explained. Decision 5's list is cut to the members that exist. A decision that a measurement refutes is put to the developer before step 3 |
| 3 | **The rules**: the two analyzers, their release lines, tests, mutation sets, the docs, decision 8's suppressions and `PROGRESS.md` | **Tests, for each rule:** <ul><li>firing on each kind of value decision 3 reports, and on each lookup decision 5 lists, in a compilation that marks a parameter and in one that cannot name the attribute;</li><li>silent on a named constant, on one passed through each path decision 3 follows, on a marked parameter's own callers, and on a lookup whose key comes from a marked parameter through a private method;</li><li>a path deeper than eight reported;</li><li>the attribute found declared in the compilation and in a reference;</li><li>a suppressed finding silent, and generated code not read;</li><li>inert where the compilation does not reference what decision 2 names, and `BNCQ3003` inert in a compilation that references a test framework, each beside a control that opens.</li></ul> **Mutation sets:** kill as declared, within 30 minutes each. <br><br>**Real code:** in scratch, the findings over decision 7's compilations are step 2's counts, and the analyzer reaches each repository's compiler |

Each step updates `PROGRESS.md` in the same change. CodeQuality releases on the developer's word.
