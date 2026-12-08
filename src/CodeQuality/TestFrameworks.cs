using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Bennewitz.Ninja.CodeQuality;

/// <summary>
/// The test frameworks whose reference makes a compilation a test project, for the rules that leave a test project alone.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A test project is told by the framework assembly it references, by its name</b>: xUnit's <c>xunit.core</c> and
/// <c>xunit.v3.core</c>, NUnit's <c>nunit.framework</c>, and MSTest's <c>Microsoft.VisualStudio.TestPlatform.TestFramework</c>
/// up to version 3 and <c>MSTest.TestFramework</c> from version 4.
/// </para>
/// <para>
/// ⚠ <b>MSTest 4 renamed its framework assembly.</b> Measured in plans/00017's step 2: MSTest 4.0.1's test projects
/// reference <c>MSTest.TestFramework</c> and not the old name, so a list holding only the old one read them as app code.
/// </para>
/// </remarks>
internal static class TestFrameworks
{
    /// <summary>The framework assemblies' names, compared as assembly names are, ignoring case.</summary>
    internal static readonly ImmutableHashSet<string> Names = ImmutableHashSet.CreateRange(
        StringComparer.OrdinalIgnoreCase,
        new[] { "xunit.core", "xunit.v3.core", "nunit.framework", "Microsoft.VisualStudio.TestPlatform.TestFramework", "MSTest.TestFramework" });

    /// <summary>Whether <paramref name="identity"/> is a test framework's assembly.</summary>
    public static bool Is(AssemblyIdentity identity) => Names.Contains(identity.Name);
}
