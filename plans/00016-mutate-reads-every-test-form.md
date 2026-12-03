# 00016 — mutate reads a test in every form xUnit runs

> Status: **approved 2026-12-03**. Supersedes nothing.

`mutate` holds a set to every test in the files it names, and it finds those tests by reading the files line by
line. `Setup.TestsIn` takes a test to be a method declared `public void Name(` or `public async Task Name(` under a
`[Fact]` or `[Theory]`, Avalonia's or xUnit's. That pattern is code moved from DiffView's runner by plan 00008, and the
repository's rules let it change only by a plan.

Two things it gets wrong, read at `main` `16b83d1` on 2026-12-03:

- **A test written `public Task Name() =>` is not a test to it.** CodeQuality's rule tests hold 110 such tests in 11
  files. A set that names one as its killer is refused ("names a killer the set's test files do not declare"). In a
  file that also holds tests it can read, such a test escapes completeness: no mutation is asked to kill it. A file
  holding only such tests reads as declaring none, and the set naming it is refused. This was found on 2026-11-19 by
  plan 00010's set, and every CodeQuality set since then names only tests written `async`.
- **An expression-bodied test has no end.** A body is taken to run from the declaration to the first line that holds
  only `}` at the declaration's own indentation. An expression body has no such line, so it runs on into the next
  block-bodied test, or to the end of the file. An `// inert-at-pin:` marker in that next test is then credited to the
  expression-bodied one, which comes first. No test file here holds a marker today, so nothing is misread yet; the
  first marker after an expression-bodied test would be.

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | **A test is a public method, `static` or not, `async` or not, returning `void`, `Task` or `ValueTask`,** under the block of attributes the reader already reads, holding a `Fact` or a `Theory` | These are the forms xUnit v3 runs. The attribute block, not the signature, is what makes it a test, so widening the signature adds no method that is not one |
| 2 | **A body ends at the first non-blank line after the declaration that is indented no deeper than the declaration**: for a block body, its closing brace; for an expression body, the next member or the class's own closing brace | It holds for both forms and is what the current rule already finds for a block body laid out as every test file here is. ⚠ A multi-line verbatim string whose lines start at the left margin would end a body early. Step 2 measures whether any test file holds one |
| 3 | **Nothing else in the reader changes**: the attribute block, the `inert-at-pin` marker, how a class is named and how a killer is matched | The rest of what plan 00008 moved stays as DiffView wrote it |
| 4 | **The tool's own tests hold each form both ways**: each new signature read as a test, a method of that form with no test attribute not read, and a marker after an expression-bodied test credited to the test whose body holds it | A reader that widened too far reads as well as one that is right, so each side gets a test |
| 5 | **A mutation set for the reader**, `tests/Testing.Mutate.Tests/Mutations/reader.json`, run with this tree's build of the tool | Each new test must be shown to fail |
| 6 | **The first line of `Setup.cs` names plan 00016** beside plan 00008 | The repository's rule for what was moved from DiffView: a file says which plans changed it |
| 7 | **No release in this plan.** The Testing family is unreleased, and the change ships in its first release, on the developer's word | The first release still waits for the trusted-publishing pattern `Bennewitz.Ninja.Testing*` |

### Dismissed

- **Reading the files with Roslyn.** It would find every test exactly, but it would add a compiler to a tool that reads
  logs and plants text edits. The line reader fails only on the cases step 2 measures.
- **Taking any method under a test attribute, whatever it returns.** `public int Name()` under `[Fact]` does not run as
  a test. Reading it as one would hold a set to a test that never fails.
- **Leaving the reader alone and writing every test `async`.** That is the workaround of 2026-11-19. It makes 110
  existing tests unusable as killers until each is rewritten, and leaves the body problem in place.

## Scope

**In:** `src/Testing.Mutate/Setup.cs`, the reader's two patterns and its body end; its tests and fixtures under
`tests/Testing.Mutate.Tests/`; `reader.json`; a sentence in `docs/testing.md` saying what a test is; `PROGRESS.md`.

**Out:** any change to how a set, a killer or a log is read; rewriting existing tests; DiffView's own copy of its
runner, if it still keeps one; the release.

## Steps

Three pull requests. The approved plan's own commit comes first, before any implementation.

| # | Step | Verified by |
|---|---|---|
| 1 | This plan, approved, in a commit of its own | The pull request's required checks pass |
| 2 | **Measure, in scratch.** A copy of the reader as it is and one as decisions 1 and 2 describe run over every test file of this repository at `main` and of DiffView at the commit then current. Each lists the tests each file declares, the files that declare none, and which test holds each marker. Also: every file under a set's `tests` in both repositories, and every multi-line verbatim string in a test file that starts a line at the left margin | Every difference between the two readings listed in `PROGRESS.md`, each explained: a test newly seen, or a marker newly credited. A test newly seen in a file a DiffView set names is one that set must kill, and is reported to DiffView, its text approved by the developer, before step 3 lands. A decision that a measurement refutes goes to the developer before step 3 |
| 3 | **The reader**: decisions 1 to 6, the tests, `reader.json`, the sentence in `docs/testing.md` and `PROGRESS.md` | **Tests:** each form read, each non-test left out, and markers credited as decision 4 says. **Mutation set:** `reader.json` kills as declared within 30 minutes. **The tool's own set**, `worktrees.json`, still runs as declared. **A CodeQuality set** naming a `public Task` killer passes `mutate --check`, which refuses it today. **Every committed set whose files step 2 found gaining a test** runs again in full, each within 30 minutes, and every test it declares, the new ones included, is killed by a mutation; one that is not gets a mutation that kills it, in the same pull request |

Each step updates `PROGRESS.md` in the same change.
