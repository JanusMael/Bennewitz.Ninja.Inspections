#!/usr/bin/env dotnet
// Post-test guard: no test was lost without a word.
//
// ⛔ A RUN THAT LOSES A TEST PASSES. On xunit.v3 3.2.2 to 4.0.2 under Microsoft.Testing.Platform, an
// error from before a test starts is dropped (xunit/xunit#3660): the summary reads "Passed!", its total
// is short, and the exit code is 0. With [AvaloniaFact] such an error is any throw from the
// application's set-up, as the race for the UI thread under PerTest isolation makes one now and then.
// xunit's own report keeps it, in its errors element, under the test's name. docs/avalonia-gotchas.md
// has the measurement, in its entry on PerTest isolation.
//
// ⚠ Every project under tests/ must have written a report, or a project nobody asked for one passes
// unread. Only the newest report of each is read, so a local run's older ones do not count.
//
// Usage, from the repository root, after
//   dotnet test --solution Inspections.slnx --no-build -c Release --report-xunit
//   dotnet run --file scripts/assert-no-lost-tests.cs -- [<tests-directory>] [<configuration>]

using System.Xml.Linq;

string tests = args.Length > 0 ? args[0] : "tests";
string configuration = args.Length > 1 ? args[1] : "Release";
if (!Directory.Exists(tests))
{
    Console.Error.WriteLine($"There is no directory '{tests}'. Run this from the repository root.");
    return 2;
}

List<string> problems = [];
int read = 0;
foreach (string project in Directory.EnumerateDirectories(tests).Order(StringComparer.Ordinal))
{
    string name = Path.GetFileName(project);
    if (!File.Exists(Path.Combine(project, name + ".csproj")))
    {
        continue;
    }

    string output = Path.Combine(project, "bin", configuration);
    FileInfo? report = Directory.Exists(output)
        ? Directory.EnumerateDirectories(output)
            .Select(framework => new DirectoryInfo(Path.Combine(framework, "TestResults")))
            .Where(results => results.Exists)
            .SelectMany(results => results.EnumerateFiles("*.xunit"))
            .MaxBy(file => file.LastWriteTimeUtc)
        : null;
    if (report is null)
    {
        problems.Add($"{name} has no report under {output}. Run its tests with --report-xunit.");
        continue;
    }

    read++;
    XElement[] errors = [.. XDocument.Load(report.FullName).Descendants("errors").Elements("error")];
    problems.AddRange(errors.Select(error =>
        $"{name}: {error.Attribute("name")?.Value ?? error.Attribute("type")?.Value}: "
        + (error.Element("failure")?.Element("message")?.Value ?? "no message").Trim()));
    Console.WriteLine($"{name}: {errors.Length} error(s) in {report.Name}");
}

if (problems.Count == 0 && read > 0)
{
    Console.WriteLine($"No test was lost, over {read} reports.");
    return 0;
}

foreach (string problem in problems)
{
    Console.Error.WriteLine($"::error::{problem.ReplaceLineEndings(" ")}");
}

Console.Error.WriteLine(read == 0 && problems.Count == 0
    ? $"There is no test project under '{tests}'."
    : "A test above was lost, though its run may have passed, or a report is missing.");
return 1;
