using System.Reflection;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.Rules;

/// <summary>
/// Reports a style aimed into a control's template, with no condition, that sets a property the template already gives the part,
/// which outranks it.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>The style matches, and changes nothing.</b> At 12.1.3 <c>BindingPriority</c> ranks what a template gives a part,
/// <c>Template</c>, above a style with no activator, <c>Style</c>, and below one with, <c>StyleTrigger</c>. Measured headless, a
/// part's <c>Background</c> stayed the template's whether the template gave it by a <c>TemplateBinding</c>, a literal, a resource
/// or a binding, and whether the style stood in an application's styles or nested in the control's own theme; a class, a
/// pseudo-class or a <c>:not()</c> anywhere in the selector made the style's win.
/// </para>
/// <para>
/// ⚠ <b>Every template the control may have is read, and each must give every part the selector picks that property.</b> For a
/// style outside a theme those are the templates of every <c>ControlTheme</c> in the scan for the control it names, one of
/// which must be the one the control has by default; for one nested in a <c>ControlTheme</c>, that theme's and those based on it.
/// </para>
/// <para>
/// ⚠ <b>What markup does not decide is named in <c>Skipped</c></b>: a control whose theme the scan does not hold, as a framework's
/// is not; one picked by a base type; one a style or an element gives a template of its own; a selector that picks nothing in the
/// templates read, which leaves what a nested template holds unread; one that names anything between <c>/template/</c> and the
/// part, which may reach what a presenter shows there; a control an element or a style gives a theme the scan does not hold;
/// and a property written after an owner on one side alone, or on a part whose type does not resolve, since a direct property
/// holds whatever is set last. A style in a <c>ContainerQuery</c> has a condition, and was measured winning.
/// </para>
/// </remarks>
public sealed class OutrankedTemplateStyleRule : IXamlRule
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <inheritdoc/>
    public string Id => "BNXQ1018";

    /// <inheritdoc/>
    public string Summary => "Every style aimed into a template, with no condition, sets what the template leaves unset.";

    /// <inheritdoc/>
    public XamlRuleResult Analyze(XamlScanContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        Analysis analysis = new(context);
        List<XamlFinding> findings = [];
        List<XamlSkip> skipped = [];
        int inspected = 0;

        foreach (XamlFile file in context.ParsedFiles.Where(Owner.IsAvaloniaMarkup))
        {
            foreach (XElement style in file.Document!.Descendants().Where(element => element.Name.LocalName == "Style"))
            {
                XElement[] setters = [.. style.Elements().Where(child => ResourceScope.SetterProperty(child) is not null)];
                if (setters.Length == 0)
                {
                    continue;
                }

                foreach ((string written, TemplateAim? aim) in StyleSelectors.AimsOf(style))
                {
                    (Parts? parts, string? why) = aim is null
                        ? (null, "its selector is written in a way this rule does not read")
                        : analysis.PartsOf(aim, style, file);
                    if (parts is null)
                    {
                        skipped.Add(new XamlSkip(
                            $"Style {written}",
                            $"{Capitalised(why!)}, so whether a template outranks what it sets is not decided from markup.",
                            file.RelativePath, ThemeReader.LineOf(style)));
                        continue;
                    }

                    foreach (XElement setter in setters)
                    {
                        string property = ResourceScope.SetterProperty(setter)!;
                        bool?[] given = [.. parts.Picked.Select(part => analysis.Gives(part, property, setter))];
                        if (given.Any(gives => gives is false))
                        {
                            inspected++;
                        }
                        else if (given.Any(gives => gives is null))
                        {
                            skipped.Add(new XamlSkip(
                                $"Style {written}",
                                $"It sets {property}, and the template gives the part a property of that name after another owner, or one "
                                + "not known to be a styled property, so whether the template outranks it is not decided from markup.",
                                file.RelativePath, ThemeReader.LineOf(setter)));
                        }
                        else
                        {
                            inspected++;
                            (XamlFile home, XElement part) = parts.Picked[0];
                            findings.Add(new XamlFinding(
                                Id,
                                file.Path,
                                file.RelativePath,
                                ThemeReader.LineOf(setter),
                                $"This style sets {property} on {parts.Shown} with no condition, and the template at "
                                + $"{CompiledPaths.Where(home, part)} gives it one, which outranks the style's, so the setter changes nothing. "
                                + "Give the selector a condition, a class, a pseudo-class or a :not() that always holds, which outranks "
                                + "the template, or change what the template gives."));
                        }
                    }
                }
            }
        }

        return new XamlRuleResult(findings, inspected) { Skipped = skipped };
    }

    private static string Capitalised(string text) => ThemeReader.Capitalised(text);

    /// <summary>The parts a selector picks in every template its control may have, and how a message names them.</summary>
    private sealed record Parts(IReadOnlyList<(XamlFile File, XElement Part)> Picked, string Shown);

    /// <summary>One scan's themes and types.</summary>
    private sealed class Analysis
    {
        private readonly ElementTypes _types;
        private readonly ResourceScope _scope;
        private readonly ThemeReader _themes;
        private readonly Definition[] _all;
        private readonly HashSet<string> _templated;
        private readonly HashSet<string> _themedElsewhere;

        internal Analysis(XamlScanContext context)
        {
            _types = new ElementTypes(context.Assemblies);
            _scope = new ResourceScope(context);
            _themes = new ThemeReader(_scope, _types);
            _all = [.. ControlThemes.In(context).Select(entry => new Definition(entry.File, entry.Theme))];
            _templated = new HashSet<string>(
                context.ParsedFiles.SelectMany(file => file.Document!.Descendants())
                    .Where(element => element.Name.LocalName != "Setter" && ThemeReader.MaySet(element, "Template"))
                    .Select(element => element.Name.LocalName),
                StringComparer.Ordinal);
            _themedElsewhere = new HashSet<string>(
                context.ParsedFiles.SelectMany(file => file.Document!.Descendants()
                        .Where(element => element.Name.LocalName != "Setter" && ThemesGiven(element, file).Any(IsElsewhere)))
                    .Select(element => element.Name.LocalName),
                StringComparer.Ordinal);
        }

        /// <summary>The parts <paramref name="aim"/> picks; or why they are not known.</summary>
        internal (Parts? Parts, string? Why) PartsOf(TemplateAim aim, XElement style, XamlFile file)
        {
            (IReadOnlyList<Definition>? themes, string host, string? why) = aim.Host is { } named ? ThemesFor(named, aim.HostIsIs, style) : ThemesAround(style, file);
            if (themes is null)
            {
                return (null, why);
            }

            List<(XamlFile File, XElement Part)> picked = [];
            foreach (Definition theme in themes)
            {
                (IReadOnlyList<Definition> chain, _, _) = _themes.ChainOf(theme, "Template");
                if (chain.SelectMany(link => link.Element.Elements().Where(child => child.Name.LocalName == "Style" && child.Attribute("Selector")?.Value.Trim() != "^"))
                        .SelectMany(nested => nested.DescendantsAndSelf())
                        .FirstOrDefault(element => ThemeReader.SetsProperty(element, "Template")) is { } other)
                {
                    return (null, $"a style nested in the ControlTheme at {theme.Where} gives {host} another template at line {ThemeReader.LineOf(other)}");
                }

                (Found template, _) = _themes.InBaseState(theme, "Template");
                List<(XamlFile File, XElement Root)> roots = [];
                if (_themes.TemplateContent(template, roots) is { } unread)
                {
                    return (null, $"the template of {host} is not read: {unread.TrimEnd('.')}");
                }

                if (roots.Count == 0)
                {
                    return (null, $"the ControlTheme at {theme.Where} sets no template for {host} in the scanned markup");
                }

                foreach ((XamlFile home, XElement root) in roots)
                {
                    foreach (XElement element in ElementsOf(root))
                    {
                        switch (Picks(aim, element))
                        {
                            case null:
                                return (null, $"{element.Name.LocalName} in the template at {CompiledPaths.Where(home, root)} is a type the scan does not resolve");
                            case true:
                                picked.Add((home, element));
                                break;
                        }
                    }
                }
            }

            string part = (aim.PartIsIs ? $":is({aim.Part})" : aim.Part) + (aim.Name is null ? string.Empty : "#" + aim.Name);
            return picked.Count == 0
                ? (null, $"{part} is nowhere in the template of {host} itself")
                : (new Parts(picked, $"{part} in the template of {host}"), null);
        }

        /// <summary>
        /// Whether the template gives <paramref name="picked"/> the property <paramref name="written"/> names; <c>null</c>
        /// where it gives one of that name and the two may differ, or where a style's value does not rank by priority.
        /// </summary>
        internal bool? Gives((XamlFile File, XElement Part) picked, string written, XElement setter)
        {
            string property = ResourceScope.PropertyName(written);
            XElement part = picked.Part;
            string suffix = "." + property;
            (string Local, XNamespace Namespace)[] spellings =
            [
                .. part.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.Namespace != Xaml)
                    .Select(attribute => (attribute.Name.LocalName, attribute.Name.Namespace))
                    .Concat(part.Elements().Select(child => (child.Name.LocalName, child.Name.Namespace)))
                    .Where(name => name.LocalName == property || name.LocalName.EndsWith(suffix, StringComparison.Ordinal)),
            ];
            if (spellings.Length == 0)
            {
                return false;
            }

            string? owner = Beyond(ResourceScope.OwnerOf(written, setter)?.Local);
            return !spellings.Any(spelling => Beyond(OwnerIn(spelling.Local)) == owner) || !IsStyled() ? null : true;

            static string? OwnerIn(string name) => name.LastIndexOf('.') is var dot and > 0 ? name[..dot] : null;

            string? Beyond(string? name) => name == part.Name.LocalName ? null : name;

            // A direct property holds one value, which whoever sets it last sets. One after an owner the part does not derive from is attached.
            bool IsStyled() =>
                BindingUse.TypeOf(_types, part) is { } type
                && ((owner is not null && ElementTypes.InChain(type, owner) is null)
                    || _types.OwnPropertyOf(type, property) is (true, var held)
                    && held?.GetType().Name.StartsWith("DirectProperty", StringComparison.Ordinal) is not true);
        }

        /// <summary>The themes a control named in a selector outside a theme may have.</summary>
        private (IReadOnlyList<Definition>? Themes, string Host, string? Why) ThemesFor(string host, bool isIs, XElement style)
        {
            if (isIs)
            {
                return (null, host, $"its selector picks every control that derives from {host}, whatever its template");
            }

            if (_templated.Contains(host) || _scope.StylesSetting([host], "Template").Count > 0)
            {
                return (null, host, $"markup in the scan gives {CompiledPaths.A(host)} a template of its own");
            }

            if (_themedElsewhere.Contains(host)
                || _scope.StylesSetting([host], "Theme").Any(given => IsElsewhere(ThemeReader.ValueOf(given.Setter, given.File))))
            {
                return (null, host, $"markup in the scan gives {CompiledPaths.A(host)} a theme the scan does not hold");
            }

            Lookup lookup = _scope.Find(ResourceScope.ImplicitKey(host), style);
            bool its = lookup.Reach == Reach.Found
                || (lookup.Reach == Reach.MayReach && _types.Resolve(host).Type is { } type && _types.IsSupplied(type));
            Definition[] themes = [.. _all.Where(theme => ControlThemes.TargetTypeOf(theme.Element) == host)];
            return its && themes.Length > 0 ? (themes, host, null) : (null, host, $"the scanned markup holds no theme {host} has by default");
        }

        /// <summary>What an element gives its own <c>Theme</c>, in any spelling.</summary>
        private static IEnumerable<Setting> ThemesGiven(XElement element, XamlFile file) =>
            element.Attributes().Where(attribute => attribute.Name.Namespace != Xaml && ResourceScope.PropertyName(attribute.Name.LocalName) == "Theme")
                .Select(attribute => new Setting(attribute.Value, null, file, element))
                .Concat(element.Elements().Where(child => child.Name.LocalName.EndsWith(".Theme", StringComparison.Ordinal))
                    .Select(child => new Setting(child.Elements().Any() ? null : child.Value, child.Elements().FirstOrDefault(), file, child)));

        /// <summary>Whether a <c>Theme</c> is given one the scanned markup does not define.</summary>
        private bool IsElsewhere(Setting given)
        {
            string? key = given.Element is { } element
                ? element.Attribute("ResourceKey")?.Value is { } named ? ResourceScope.NormalizeKey(named) : null
                : ResourceScope.ReferencedKey(given.Text!);
            return !(given.Element?.Name.LocalName is "ControlTheme" or "Null" or "NullExtension" || (given.Text is { } text && ThemeReader.IsNull(text)))
                   && (key is null || _scope.DefinitionsOf(key).Count == 0);
        }

        /// <summary>The theme a style is nested in, and those based on it, which hold its styles too.</summary>
        private (IReadOnlyList<Definition>? Themes, string Host, string? Why) ThemesAround(XElement style, XamlFile file)
        {
            XElement home = style.Ancestors().First(ancestor => ancestor.Name.LocalName == "ControlTheme");
            string host = ControlThemes.TargetTypeOf(home) ?? "its control";
            Definition[] based = [.. _all.Where(theme => theme.Element != home && _themes.ChainOf(theme).Themes.Any(link => link.Element == home))];
            return ([new Definition(file, home), .. based], host, null);
        }

        /// <summary>The elements a template places itself, without what a template nested in it holds, or what its resources and styles do.</summary>
        private static IEnumerable<XElement> ElementsOf(XElement root) =>
            root.Elements().SelectMany(child =>
                child.Name.LocalName is var name && name.Contains('.', StringComparison.Ordinal)
                    ? name.EndsWith(".Resources", StringComparison.Ordinal) || name.EndsWith(".Styles", StringComparison.Ordinal) ? [] : ElementsOf(child)
                    : name.EndsWith("Template", StringComparison.Ordinal) ? [] : ElementsOf(child).Prepend(child));

        /// <summary>Whether a part of a template is one the selector picks; <c>null</c> where its type does not say.</summary>
        private bool? Picks(TemplateAim aim, XElement element)
        {
            if (aim.Name is not null && (element.Attribute("Name") ?? element.Attribute(Xaml + "Name"))?.Value.Trim() != aim.Name)
            {
                return false;
            }

            if (aim.Part is not { } wanted)
            {
                return true;
            }

            Type? type = BindingUse.TypeOf(_types, element);
            return type is null ? (!aim.PartIsIs && element.Name.LocalName == wanted ? true : aim.PartIsIs && element.Name.LocalName != wanted ? null : aim.PartIsIs)
                : aim.PartIsIs ? _types.SelectorChainOf(type).Contains(wanted, StringComparer.Ordinal)
                : _types.StyleKeyOf(type).Name == wanted;
        }
    }
}
