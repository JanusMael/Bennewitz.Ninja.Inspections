using System.Reflection;
using Bennewitz.Ninja.XamlQuality;

namespace XamlQuality.Tests.Rules;

/// <summary>
/// A fresh folder of markup for one test, scanned by one rule: what <c>BNXQ1012</c> to <c>BNXQ1022</c> are run over,
/// <c>BNXQ1017</c> to <c>BNXQ1021</c> with this assembly, whose fakes stand for a consumer's compiled code.
/// </summary>
internal sealed class MarkupFolder : IDisposable
{
    /// <summary>Avalonia's namespaces, as a root element declares them.</summary>
    public const string Avalonia =
        "xmlns=\"https://github.com/avaloniaui\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:local=\"using:App\"";

    /// <summary>WPF's namespaces, as a root element declares them.</summary>
    public const string Wpf =
        "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "xq-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>What <paramref name="rule"/> says about a view holding <paramref name="content"/>, and about any <paramref name="others"/>.</summary>
    public static XamlRuleResult Analyze(IXamlRule rule, string content, params string[] others)
    {
        using MarkupFolder folder = new();
        folder.Write("View.axaml", $"<UserControl {Avalonia}>\n{content}\n</UserControl>");
        for (int index = 0; index < others.Length; index++)
        {
            folder.Write($"Other{index}.axaml", others[index]);
        }

        return folder.Run(rule);
    }

    /// <summary>
    /// The same, scanned with this assembly, whose <c>CompiledFakes</c> the view names by the prefix <c>m</c>.
    /// </summary>
    public static XamlRuleResult AnalyzeCompiled(IXamlRule rule, string content, params string[] others)
    {
        using MarkupFolder folder = new();
        folder.Write("View.axaml", $"<UserControl {Avalonia} xmlns:m=\"using:XamlQuality.Tests.Rules.CompiledFakes\">\n{content}\n</UserControl>");
        for (int index = 0; index < others.Length; index++)
        {
            folder.Write($"Other{index}.axaml", others[index]);
        }

        return folder.Run(rule, typeof(MarkupFolder).Assembly);
    }

    public void Write(string name, string markup) => File.WriteAllText(Path.Combine(_root, name), markup);

    public XamlRuleResult Run(IXamlRule rule, params Assembly[] assemblies) => rule.Analyze(XamlScanContext.Load(_root).WithAssemblies(assemblies));

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
