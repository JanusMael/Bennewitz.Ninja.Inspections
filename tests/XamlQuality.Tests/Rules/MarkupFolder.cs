using Bennewitz.Ninja.XamlQuality;

namespace XamlQuality.Tests.Rules;

/// <summary>A fresh folder of markup for one test, scanned by one rule: what the rules that read markup alone are run over.</summary>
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

    public void Write(string name, string markup) => File.WriteAllText(Path.Combine(_root, name), markup);

    public XamlRuleResult Run(IXamlRule rule) => rule.Analyze(XamlScanContext.Load(_root));

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
