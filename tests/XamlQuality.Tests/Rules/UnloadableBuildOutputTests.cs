using Bennewitz.Ninja.XamlQuality;
using Bennewitz.Ninja.XamlQuality.Rules;

namespace XamlQuality.Tests.Rules;

/// <summary>
/// The rules that read compiled code, handed build output whose dependency does not load.
/// </summary>
/// <remarks>
/// ⭐ <b>A rule returns findings; it never throws.</b> Before this, <see cref="TemplatePartRule"/>
/// threw <c>FileNotFoundException</c> from the first method body that named a type it could not load,
/// and <see cref="KeyBindingFocusRule"/> told the consumer to pass the assembly they had passed.
/// <see cref="CustomControlPeerRule"/>, <see cref="ItemContainerNameRule"/> and
/// <see cref="ItemContainerBackgroundRule"/> read compiled code too, and are held to the same, as are the five from
/// <see cref="DataErrorInfoRule"/> to <see cref="VariantlessLookupRule"/>. The fixture is <see cref="UnloadableAssembly"/>.
/// </remarks>
public sealed class UnloadableBuildOutputTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("xq-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_root)) { Directory.Delete(_root, recursive: true); }
    }

    private XamlScanContext Scan(string markup)
    {
        File.WriteAllText(Path.Combine(_root, "View.axaml"), markup);
        return XamlScanContext.Load(_root).WithAssemblies([UnloadableAssembly.Consumer]);
    }

    private static string Themes(params string[] targets) =>
        "<ResourceDictionary xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">"
        + string.Concat(targets.Select(target =>
            $"<ControlTheme x:Key=\"{target}Theme\" TargetType=\"{target}\"><Setter Property=\"Template\"><ControlTemplate>"
            + $"<Border Name=\"PART_{(target == "Thing" ? "Knob" : target)}\" /></ControlTemplate></Setter></ControlTheme>"))
        + "</ResourceDictionary>";

    private static string KeyBindingOn(string host) =>
        $"<UserControl xmlns=\"https://github.com/avaloniaui\"><{host}><{host}.KeyBindings>"
        + $"<KeyBinding Gesture=\"Ctrl+K\" /></{host}.KeyBindings></{host}></UserControl>";

    private static string ItemsSourceOn(string host) =>
        $"<UserControl xmlns=\"https://github.com/avaloniaui\"><{host} ItemsSource=\"{{Binding Rows}}\" /></UserControl>";

    /// <summary>
    /// ⛔ BNXQ1003's control whose base type does not load is named with what stopped it. Read as a
    /// framework control, as it was, its theme was passed over in silence.
    /// </summary>
    [Fact]
    public void BNXQ1003_AControlThatDoesNotLoad_IsNamedWithWhatStoppedIt()
    {
        XamlRuleResult result = new TemplatePartRule().Analyze(Scan(Themes("Thing")));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped, entry => entry.Subject == "Thing");
        Assert.Contains("Consumer, which the scan was given, defines it, but it could not be loaded", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("Dep could not be found", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// ⛔ A method whose body names a type that does not load costs only itself. The constant is
    /// still read and checked, and the control is named for the code that could not be.
    /// </summary>
    [Fact]
    public void BNXQ1003_AMethodWhoseLocalsDoNotLoad_CostsOnlyItself()
    {
        XamlRuleResult result = new TemplatePartRule().Analyze(Scan(Themes("Plain")));

        Assert.Empty(result.Findings);
        Assert.Equal(1, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal("Plain", skip.Subject);
        Assert.Contains("Part of its code could not be read", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("Dep could not be found", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// ⛔ A nested type that loads while the type enclosing it does not, as a lambda's closure does,
    /// is not a reason to throw, nor a control to report. The unthemed <c>Plain</c> is named, which
    /// shows the assembly's types were read.
    /// </summary>
    [Fact]
    public void BNXQ1003_ANestedTypeWhoseOwnerDoesNotLoad_DoesNotThrow()
    {
        XamlRuleResult result = new TemplatePartRule().Analyze(Scan(Themes()));

        Assert.Empty(result.Findings);
        Assert.Contains(result.Skipped, skip => skip.Subject == "Plain");
        Assert.DoesNotContain(result.Skipped, skip => skip.Subject is "Thing" or "Closure");
    }

    /// <summary>⚠ A theme for a type the scanned assemblies do not define is still not the scan's to explain.</summary>
    [Fact]
    public void BNXQ1003_AFrameworkControlsTheme_IsStillNotExplained()
    {
        XamlRuleResult result = new TemplatePartRule().Analyze(Scan(Themes("Button")));

        Assert.Contains(result.Skipped, skip => skip.Subject == "Plain");
        Assert.DoesNotContain(result.Skipped, skip => skip.Subject == "Button");
    }

    /// <summary>
    /// ⛔ BNXQ1006's themed control that does not load is named with what stopped it: neither reported,
    /// which would blame a peer nobody read, nor passed over as a framework control's theme.
    /// </summary>
    [Fact]
    public void BNXQ1006_AControlThatDoesNotLoad_IsNamedWithWhatStoppedIt()
    {
        XamlRuleResult result = new CustomControlPeerRule().Analyze(Scan(Themes("Thing")));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal("Thing", skip.Subject);
        Assert.Contains("Consumer, which the scan was given, defines it, but it could not be loaded", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("Dep could not be found", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// ⛔ BNXQ1006 never throws on a control that loads but whose peer method cannot be resolved, here
    /// for an overload whose parameter's type does not load. The control is named with what stopped it.
    /// </summary>
    [Fact]
    public void BNXQ1006_APeerMethodThatCannotBeRead_IsNamedNotThrown()
    {
        XamlRuleResult result = new CustomControlPeerRule().Analyze(Scan(Themes("Overloaded")));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal("Overloaded", skip.Subject);
        Assert.Contains("Its chain could not be read: Dep could not be found", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    /// ⛔ BNXQ1005 says the control is there and did not load. It said the control was not in the
    /// assemblies the scan was given, and told the consumer to pass the one they had passed.
    /// </summary>
    [Fact]
    public void BNXQ1005_AControlThatDoesNotLoad_SaysSo_NotThatItWasNotPassed()
    {
        XamlRuleResult result = new KeyBindingFocusRule().Analyze(Scan(KeyBindingOn("Thing")));

        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Contains("Thing, defined in Consumer, could not be loaded: Dep could not be found", skip.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Pass the assembly that defines it", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>⚠ A type in an assembly the scanned ones reference, which did not load, is named as that.</summary>
    [Fact]
    public void BNXQ1005_AReferencedAssemblyThatDoesNotLoad_IsNamed()
    {
        XamlRuleResult result = new KeyBindingFocusRule().Analyze(Scan(KeyBindingOn("DepBase")));

        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Contains("DepBase is not a type in the scanned assemblies, and Dep, which they reference, could not be loaded", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>⛔ BNXQ1009 says the same of a control that does not load, rather than throwing or guessing.</summary>
    [Fact]
    public void BNXQ1009_AControlThatDoesNotLoad_SaysSo_NotThatItWasNotPassed()
    {
        XamlRuleResult result = new ItemContainerNameRule().Analyze(Scan(ItemsSourceOn("Thing")));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal("Thing", skip.Subject);
        Assert.Contains("Thing, defined in Consumer, could not be loaded: Dep could not be found", skip.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Pass the assembly that defines it", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>⛔ BNXQ1010 says the same of a control that does not load, rather than throwing or guessing.</summary>
    [Fact]
    public void BNXQ1010_AControlThatDoesNotLoad_SaysSo_NotThatItWasNotPassed()
    {
        XamlRuleResult result = new ItemContainerBackgroundRule().Analyze(Scan(ItemsSourceOn("Thing")));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        XamlSkip skip = Assert.Single(result.Skipped);
        Assert.Equal("Thing", skip.Subject);
        Assert.Contains("Thing, defined in Consumer, could not be loaded: Dep could not be found", skip.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("Pass the assembly that defines it", skip.Reason, StringComparison.Ordinal);
    }

    /// <summary>A view whose root declares what the five rules below read about the type that does not load.</summary>
    private XamlScanContext ScanOf(string content) => Scan(
        "<UserControl xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
        + $"xmlns:f=\"using:Fixtures\">{content}</UserControl>");

    /// <summary>⛔ BNXQ1017 names a data type that does not load, rather than throwing or calling it clean.</summary>
    [Fact]
    public void BNXQ1017_ADataTypeThatDoesNotLoad_IsNamed()
    {
        XamlRuleResult result = new DataErrorInfoRule().Analyze(ScanOf("<StackPanel x:DataType=\"f:Thing\" />"));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Equal("f:Thing", Assert.Single(result.Skipped).Subject);
    }

    /// <summary>⛔ BNXQ1018 names a style whose part does not load, since it cannot tell a styled property from a direct one there.</summary>
    [Fact]
    public void BNXQ1018_AControlThatDoesNotLoad_DoesNotThrow()
    {
        XamlRuleResult result = new OutrankedTemplateStyleRule().Analyze(ScanOf(
            "<UserControl.Resources><ControlTheme x:Key=\"{x:Type f:Thing}\" TargetType=\"f:Thing\"><Setter Property=\"Template\"><ControlTemplate>"
            + "<f:Thing Name=\"Part\" Tag=\"1\" /></ControlTemplate></Setter><Style Selector=\"^ /template/ f|Thing#Part\">"
            + "<Setter Property=\"Tag\" Value=\"2\" /></Style></ControlTheme></UserControl.Resources>"));

        Assert.Empty(result.Findings);
        Assert.Single(result.Skipped);
    }

    /// <summary>⛔ BNXQ1019 names a converter that does not load.</summary>
    [Fact]
    public void BNXQ1019_AConverterThatDoesNotLoad_IsNamed()
    {
        XamlRuleResult result = new ThrowingConvertBackRule().Analyze(ScanOf(
            "<UserControl.Resources><f:Thing x:Key=\"C\" /></UserControl.Resources><f:Plain Tag=\"{Binding A, Mode=TwoWay, Converter={StaticResource C}}\" />"));

        Assert.Empty(result.Findings);
        Assert.Contains("is of a type this rule does not read", Assert.Single(result.Skipped).Reason, StringComparison.Ordinal);
    }

    /// <summary>⛔ BNXQ1020 names a path whose data type does not load.</summary>
    [Fact]
    public void BNXQ1020_ADataTypeThatDoesNotLoad_IsNamed()
    {
        XamlRuleResult result = new NullablePathStepRule().Analyze(ScanOf("<f:Plain x:DataType=\"f:Thing\" Tag=\"{Binding A.B}\" />"));

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.Inspected);
        Assert.Single(result.Skipped);
    }

    /// <summary>⛔ BNXQ1021 names each type whose code it could not read, with what stopped it.</summary>
    [Fact]
    public void BNXQ1021_ATypeThatDoesNotLoad_IsNamedWithWhatStoppedIt()
    {
        XamlRuleResult result = new VariantlessLookupRule().Analyze(ScanOf(""));

        Assert.Empty(result.Findings);
        XamlSkip skip = Assert.Single(result.Skipped, entry => entry.Subject == "Thing");
        Assert.Contains("it could not be loaded: Dep could not be found", skip.Reason, StringComparison.Ordinal);
        Assert.Contains("So the resources its code looks up are not read", skip.Reason, StringComparison.Ordinal);
    }
}
