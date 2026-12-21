using System.Xml;
using System.Xml.Linq;

namespace Bennewitz.Ninja.XamlQuality.ThemeAudit;

/// <summary>
/// A variant discovered while walking a theme: its raw key, readable name, and the XML namespace
/// declarations the raw key depends on (<c>{x:Static semi:SemiTheme.Aquatic}</c> needs <c>x</c>
/// and <c>semi</c>), so a generated dictionary can declare the same key.
/// </summary>
internal sealed record VariantId(string Key, string DisplayName, IReadOnlyDictionary<string, string> Namespaces);

/// <summary>
/// The raw material a <see cref="ThemeInventory"/> is built from: the variants the theme declares, the
/// dictionary its entry is and each one the configuration merges after it, any include or code-behind
/// reference that could not be resolved, and every file walked with the source it was reached through; and, by
/// plans/00007, the theme's own reading: every reference the entry's walk met outside a preview, what that walk left
/// unresolved, and the definitions a control theme, a style or a template holds; and each theme dictionary the XAML
/// compiler drops.
/// </summary>
internal sealed record WalkResult(
    IReadOnlyList<VariantId> Variants,
    ResourceNode Entry,
    IReadOnlyList<ResourceNode> Merges,
    IReadOnlyList<UnresolvedInclude> Unresolved,
    IReadOnlyList<SourcedFile> Files,
    IReadOnlyList<ThemeRead> Reads,
    IReadOnlyList<UnresolvedInclude> EntryUnresolved,
    IReadOnlySet<ResourceDefinition> Scoped,
    IReadOnlyList<DroppedThemeDictionary> Dropped);

/// <summary>
/// One file a row of the audit reads, and the source of the row's configuration it came from: the theme itself, one of
/// its links or its merged files, or one of a consumer's directories.
/// </summary>
/// <remarks>
/// ⭐ <b>A file's source is how it was reached, never where it sits.</b> Each source may be checked out apart from the
/// others, so a source read off the paths would change with the checkout, which the digest must not.
/// </remarks>
internal readonly record struct SourcedFile(string File, string Source);

/// <summary>
/// One dictionary as Avalonia 12.1.3 holds it, which its lookup, <c>ResourceDictionary.TryGetResource</c>,
/// searches in this order: its own entries; its theme dictionary for the variant asked, those that variant
/// inherits, then <c>Default</c>'s; its merged dictionaries, the last first; and, for a <c>Styles</c>, the
/// files its <c>StyleInclude</c>s name, the last first.
/// </summary>
/// <remarks>
/// <para>
/// ⭐ <b>A node keeps where it was loaded, which a flattened map cannot.</b> A <c>StaticResource</c> alias
/// searches the dictionaries from the one holding it out to its root, then the application, by plans/00006;
/// <see cref="Parent"/> is that chain. A dictionary's own elements that are not dictionaries, a
/// <c>ControlTheme</c>'s or a <c>Style</c>'s resources among them, are read as its own entries, and so is what a file
/// its <c>MergeResourceInclude</c> names holds, which the compiler puts in it, as <see cref="MergePlan"/> says.
/// </para>
/// <para>
/// ⚠ <b>A dictionary with a class of its own, entered by its element, is a root, and is built at once.</b>
/// Measured headless on 2026-10-20: an alias in it does not see the dictionary that holds it, and resolves
/// while the class is constructed, not at its first lookup, when the application holds only what it held
/// before the theme was built.
/// </para>
/// <para>
/// ⚠ <b>What a merge adds to an included theme dictionary is found in it, and does not search it.</b> Measured on
/// 2026-12-15: an alias in an inline theme dictionary whose entries the compiler puts in an included one finds neither
/// that one's keys nor its own dictionary's, and starts at the dictionary around both. <see cref="Added"/> holds such a
/// dictionary, and <see cref="OutsideChain"/> marks it.
/// </para>
/// </remarks>
internal sealed class ResourceNode(ResourceNode? parent, string? variant, bool builtAtOnce)
{
    /// <summary>The dictionary around this one in its root's chain; <c>null</c> for a root.</summary>
    public ResourceNode? Parent { get; } = parent;

    /// <summary>The display name of the theme dictionary this one is, which an alias in it resolves in; <c>null</c> for none.</summary>
    public string? Variant { get; } = variant;

    /// <summary>Whether this root is a dictionary with a class of its own, whose aliases resolve when it is constructed.</summary>
    public bool BuiltAtOnce { get; } = builtAtOnce;

    /// <summary>Whether a search out along a chain passes this dictionary by, whose entries are another's.</summary>
    public bool OutsideChain { get; init; }

    /// <summary>The inline theme dictionaries whose entries a merge added to this included one, searched as its own.</summary>
    public List<ResourceNode> Added { get; } = [];

    /// <summary>The dictionaries an alias in this one searches, out to its root.</summary>
    public IEnumerable<ResourceNode> Chain
    {
        get
        {
            for (ResourceNode? node = this; node is not null; node = node.Parent)
            {
                if (!node.OutsideChain)
                {
                    yield return node;
                }
            }
        }
    }

    /// <summary>The keys it defines itself, the last of one key in it winning.</summary>
    public Dictionary<string, ResourceDefinition> Own { get; } = new(StringComparer.Ordinal);

    /// <summary>Its theme dictionaries, by variant display name, the first of a name declared winning.</summary>
    public Dictionary<string, ResourceNode> Themes { get; } = new(StringComparer.Ordinal);

    /// <summary>Its merged dictionaries, in the order declared; searched last to first.</summary>
    public List<ResourceNode> Merged { get; } = [];

    /// <summary>The files its <c>StyleInclude</c>s name, in the order declared; searched after <see cref="Merged"/>, last to first.</summary>
    public List<ResourceNode> Styles { get; } = [];

    /// <summary>The root of this node's chain.</summary>
    public ResourceNode Root
    {
        get
        {
            ResourceNode node = this;
            while (node.Parent is not null)
            {
                node = node.Parent;
            }

            return node;
        }
    }

    /// <summary>The variant an alias in this node resolves in: the nearest theme dictionary's on its chain, else <c>null</c>.</summary>
    public string? ResolutionVariant => Chain.FirstOrDefault(node => node.Variant is not null)?.Variant;
}

/// <summary>
/// Walks a theme's resource graph into the dictionaries Avalonia builds from it, carrying a variant
/// context, so a key is attributed to the variant whose <c>ThemeDictionaries</c> slot it was reached
/// through — even when that slot is in a file included lower down (Semi selects its Light/Dark palettes
/// inside a shared <c>Tokens/_index</c>, not the entry). Follows <c>ResourceInclude</c>, <c>MergeResourceInclude</c>,
/// <c>StyleInclude</c> (Fluent and Simple reach their control themes that way), inline dictionaries, and
/// code-behind dictionary elements resolved by <see cref="XClassIndex"/> or supplied by a declared
/// provider (a <c>ResourceProvider</c> implemented in code, such as Fluent's accent colours). The entry
/// and each merged file are roots of their own, as an application holds them.
/// </summary>
internal static class ThemeGraphWalker
{
    private static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly string[] IncludeElements = ["ResourceInclude", "MergeResourceInclude", "StyleInclude"];

    public static WalkResult Walk(ThemeSource source)
    {
        string root = Path.GetFullPath(source.BaseDirectory);
        XClassIndex classIndex = XClassIndex.Build(root);

        Walker walker = new(root, source, classIndex);
        ResourceNode entry = walker.WalkRoot(Path.GetFullPath(source.EntryFile), "entry", Walker.OwnSource);
        List<ResourceNode> merges = [.. (source.Merge ?? []).Select((merged, i) => walker.WalkRoot(Path.GetFullPath(merged), "merge", $"merge {i}"))];
        return walker.ToResult(entry, merges);
    }

    private sealed class Walker(string root, ThemeSource source, XClassIndex classIndex)
    {
        /// <summary>The source of the theme's own files: its entry, and whatever is reached through its base directory.</summary>
        public const string OwnSource = "theme";

        private readonly Dictionary<string, VariantId> _variants = new(StringComparer.Ordinal);
        private readonly List<UnresolvedInclude> _unresolved = [];
        private readonly List<string> _files = [];
        private readonly Dictionary<string, string> _sources = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (XDocument? Document, string? Failure)> _documents = new(StringComparer.Ordinal);
        private readonly HashSet<string> _read = new(StringComparer.Ordinal);
        private readonly HashSet<XElement> _notMerging = [];
        private readonly Dictionary<(XElement Element, string Context), ResourceDefinition> _definitions = [];
        private readonly HashSet<string> _walked = new(StringComparer.Ordinal);
        private readonly List<string> _chain = [];
        private readonly List<ThemeRead> _reads = [];
        private readonly List<UnresolvedInclude> _entryUnresolved = [];
        private readonly HashSet<ResourceDefinition> _scoped = new(ReferenceEqualityComparer.Instance);
        private readonly List<DroppedThemeDictionary> _dropped = [];
        private bool _inEntry;
        private bool _inDropped;
        private int _quiet;

        /// <summary>
        /// A file walked as a root of its own, as an application holds a theme or a dictionary it loads; the theme's own
        /// reading is taken from the <c>entry</c>'s walk alone, since a merged file is the configuration's.
        /// </summary>
        public ResourceNode WalkRoot(string file, string route, string from)
        {
            ResourceNode node = new(parent: null, variant: null, builtAtOnce: false);
            _sources.TryAdd(file, from);
            _inEntry = route == "entry";
            WalkFile(file, node, context: null, route);
            _inEntry = false;
            return node;
        }

        /// <summary>
        /// Walks <paramref name="file"/> into <paramref name="node"/>, the dictionary it is. A file is walked again
        /// wherever it is included, since each include builds a dictionary of its own; what it cannot resolve is
        /// reported once for each variant it is walked under, and a file that includes itself stops there. A file merged
        /// into <paramref name="node"/> is placed by the <paramref name="merging"/> of the dictionary that merges it.
        /// </summary>
        private void WalkFile(string file, ResourceNode node, VariantId? context, string route, Merging? merging = null)
        {
            if (_chain.Contains(file, StringComparer.Ordinal))
            {
                return;
            }

            bool repeated = !_walked.Add(file + "\0" + (context?.Key ?? string.Empty));
            _quiet += repeated ? 1 : 0;
            try
            {
                (XDocument? document, string? failure) = Load(file);
                if (failure is not null)
                {
                    Report(new UnresolvedInclude(file, file, failure));
                }

                if (document?.Root is { } documentRoot)
                {
                    _chain.Add(file);
                    Process(documentRoot, file, node, context, route, merging);
                    _chain.RemoveAt(_chain.Count - 1);
                }
            }
            finally
            {
                _quiet -= repeated ? 1 : 0;
            }
        }

        /// <summary>A file the walk reaches, which <see cref="ThemeInventory.Files"/> lists in the order it first does.</summary>
        private (XDocument? Document, string? Failure) Load(string file)
        {
            (XDocument? Document, string? Failure) loaded = Read(file);
            if (loaded.Document is not null && _read.Add(file))
            {
                _files.Add(file);
            }

            return loaded;
        }

        private (XDocument? Document, string? Failure) Read(string file)
        {
            if (_documents.TryGetValue(file, out (XDocument? Document, string? Failure) loaded))
            {
                return loaded;
            }

            if (!File.Exists(file))
            {
                loaded = (null, "file not found");
            }
            else
            {
                try
                {
                    loaded = (XDocument.Load(file, LoadOptions.SetLineInfo), null);
                }
                catch (XmlException ex)
                {
                    loaded = (null, $"not well-formed XML: {ex.Message}");
                }
            }

            _documents[file] = loaded;
            return loaded;
        }

        private void Report(UnresolvedInclude unresolved)
        {
            if (_quiet == 0)
            {
                _unresolved.Add(unresolved);
                if (_inEntry)
                {
                    _entryUnresolved.Add(unresolved);
                }
            }
        }

        /// <summary>
        /// Walks what <paramref name="element"/> holds into <paramref name="node"/>, recording each reference as reached by
        /// <paramref name="route"/>. A dictionary that merges files has what it and they hold placed by one
        /// <paramref name="merging"/>, which it makes where none is given.
        /// </summary>
        private void Process(XElement element, string file, ResourceNode node, VariantId? context, string route, Merging? merging = null)
        {
            if (merging is null && !_notMerging.Contains(element) && MergePlan.Of(element, file, TargetOf) is { } plan)
            {
                merging = new Merging(plan, node);
                Process(element, file, node, context, route, merging);
                merging.Finish();
                return;
            }

            foreach (XElement child in element.Elements())
            {
                string localName = child.Name.LocalName;

                if (localName.EndsWith("ThemeDictionaries", StringComparison.Ordinal))
                {
                    foreach (XElement slotChild in child.Elements())
                    {
                        XAttribute? key = slotChild.Attribute(XamlNamespace + "Key");
                        if (key is null)
                        {
                            continue;
                        }

                        VariantId variant = Register(key.Value, slotChild);
                        if (merging is not null)
                        {
                            WalkTheme(slotChild, file, node, variant, route, merging);
                        }
                        else if (Descend(slotChild, file, node, variant, variant.DisplayName, route) is { } slot)
                        {
                            node.Themes.TryAdd(variant.DisplayName, slot);
                        }
                    }
                }
                else if (localName.EndsWith("MergedDictionaries", StringComparison.Ordinal))
                {
                    foreach (XElement slotChild in child.Elements())
                    {
                        if (merging is not null && merging.Plan.PutsIn(slotChild))
                        {
                            Include(slotChild, file, node, context, variant: null, route + ">MergeResourceInclude", into: node, merging);
                        }
                        else if (Descend(slotChild, file, node, context, variant: null, route) is { } merged)
                        {
                            if (merging is null)
                            {
                                node.Merged.Add(merged);
                            }
                            else
                            {
                                merging.Add(slotChild, merged);
                            }
                        }
                    }
                }
                else if (localName == "StyleInclude")
                {
                    if (Include(child, file, node, context, variant: null, route + ">StyleInclude") is { } included)
                    {
                        node.Styles.Add(included);
                    }
                }
                else
                {
                    if (child.Attribute(XamlNamespace + "Key") is { } keyed)
                    {
                        node.Own[keyed.Value] = DefinitionOf(child, file, context);
                    }

                    Record(child, file, node, context, route);
                    Process(child, file, node, context, route);
                }
            }
        }

        /// <summary>The dictionary a <c>MergeResourceInclude</c> in <paramref name="includingFile"/> names, read without listing its file.</summary>
        private MergeTarget? TargetOf(XElement include, string includingFile)
        {
            return include.Attribute("Source")?.Value is { } written
                   && ResourceIncludeResolver.TryResolveSource(written.Trim(), includingFile, root, source.AssemblyName, out string resolved, out _, source.Links)
                   && Read(resolved).Document?.Root is { } target
                ? new MergeTarget(resolved, target)
                : null;
        }

        /// <summary>
        /// Walks one theme dictionary of a dictionary that merges files into the one its <paramref name="merging"/> puts it in.
        /// One the compiler drops is walked for its files alone, into a dictionary nothing holds, and its references are none
        /// of the theme's.
        /// </summary>
        private void WalkTheme(XElement slot, string file, ResourceNode node, VariantId variant, string route, Merging merging)
        {
            if (merging.Plan.ThemeOf(slot) is not { } placed)
            {
                // Reached twice, a file may be dropped one way alone, and what a dropped one holds is lost with it.
                DroppedThemeDictionary dropped = new(file, ThemeReads.LineOf(slot), variant.DisplayName, slot.Attribute("Source")?.Value.Trim() ?? slot.Name.LocalName);
                if (!_inDropped && MergePlan.Loses(slot) && !_dropped.Contains(dropped))
                {
                    _dropped.Add(dropped);
                }

                (bool inEntry, bool inDropped) = (_inEntry, _inDropped);
                (_inEntry, _inDropped) = (false, true);
                Descend(slot, file, node, variant, variant.DisplayName, route);
                (_inEntry, _inDropped) = (inEntry, inDropped);
                return;
            }

            ResourceNode theme = merging.ThemeAt(placed.Leader, node, variant.DisplayName);
            ResourceNode into = theme;
            if (placed.Leader != slot && !MergePlan.IsInline(placed.Leader))
            {
                _notMerging.Add(slot);
                into = new ResourceNode(node, variant.DisplayName, builtAtOnce: false) { OutsideChain = true };
                theme.Added.Add(into);
            }

            int held = into.Merged.Count;
            if (Descend(slot, file, node, variant, variant.DisplayName, route, into) is { } walked)
            {
                List<ResourceNode> merged = [];
                if (walked == into)
                {
                    merged = into.Merged[held..];
                    into.Merged.RemoveRange(held, merged.Count);
                    walked = theme;
                }

                merging.Add(placed.Rank, variant.DisplayName, walked, merged);
            }
        }

        /// <summary>
        /// Records each reference <paramref name="element"/> itself writes, in the entry's walk and outside a preview, with
        /// the keyed entry holding it as this walk defined it.
        /// </summary>
        private void Record(XElement element, string file, ResourceNode node, VariantId? context, string route)
        {
            if (!_inEntry)
            {
                return;
            }

            bool read = false;
            XElement? holder = null;
            foreach ((bool dynamic, string key) in ThemeReads.WrittenOn(element))
            {
                if (!read)
                {
                    if (ThemeReads.InPreview(element))
                    {
                        return;
                    }

                    holder = ThemeReads.HolderOf(element);
                    read = true;
                }

                ResourceDefinition? held = holder is null ? null : _definitions.GetValueOrDefault((holder, context?.Key ?? string.Empty));
                _reads.Add(new ThemeRead(key, dynamic, file, ThemeReads.LineOf(element), node, held, ThemeReads.HoldsOf(element, holder), route));
            }
        }

        /// <summary>
        /// The dictionary a <c>ThemeDictionaries</c> or <c>MergedDictionaries</c> child builds, inside
        /// <paramref name="parent"/>; <paramref name="variant"/> is the theme dictionary's display name, for a slot. An inline
        /// one or an include is walked into <paramref name="into"/> where one is given.
        /// </summary>
        private ResourceNode? Descend(XElement element, string includingFile, ResourceNode parent, VariantId? context, string? variant, string route, ResourceNode? into = null)
        {
            string localName = element.Name.LocalName;
            string slot = variant is null ? string.Empty : "theme-";

            if (IncludeElements.Contains(localName, StringComparer.Ordinal))
            {
                return Include(element, includingFile, parent, context, variant, route + ">" + slot + localName, into);
            }

            if (localName == "ResourceDictionary")
            {
                ResourceNode inline = into ?? new(parent, variant, builtAtOnce: false);
                Process(element, includingFile, inline, context, route + ">" + slot + "inline"); // inline dictionary; its keys take this context
                return inline;
            }

            if (classIndex.TryResolve(localName, out string file, out string reason))
            {
                // A code-behind dictionary element (e.g. <semi:Light/>), by x:Class: constructed with new, it is a root
                // of its own, and a dictionary built at once. The index is of the theme's base directory.
                _sources.TryAdd(file, OwnSource);
                bool dictionary = Load(file).Document?.Root?.Name.LocalName == "ResourceDictionary";
                ResourceNode own = new(parent: null, variant: null, builtAtOnce: dictionary);
                WalkFile(file, own, context, route + ">" + slot + "class");
                return own;
            }

            if (source.Providers is not null && source.Providers.TryGetValue(localName, out IReadOnlyDictionary<string, string?>? provided))
            {
                ResourceNode supplied = new(parent, variant, builtAtOnce: false);
                foreach ((string key, string? literal) in provided)
                {
                    supplied.Own[key] = new ResourceDefinition(ProvidedValue(literal), null, null);
                }

                return supplied;
            }

            Report(new UnresolvedInclude(includingFile, localName, reason));
            return null;
        }

        /// <summary>
        /// The dictionary an include builds inside <paramref name="parent"/>, whose chain it continues, reached by
        /// <paramref name="route"/>; or <paramref name="into"/>, where one is given.
        /// </summary>
        private ResourceNode? Include(
            XElement element, string includingFile, ResourceNode parent, VariantId? context, string? variant, string route, ResourceNode? into = null, Merging? merging = null)
        {
            string? includeSource = element.Attribute("Source")?.Value;
            if (string.IsNullOrWhiteSpace(includeSource))
            {
                return null;
            }

            if (ResourceIncludeResolver.TryResolveSource(includeSource.Trim(), includingFile, root, source.AssemblyName,
                                                         out string resolved, out string reason, source.Links))
            {
                ResourceNode included = into ?? new(parent, variant, builtAtOnce: false);
                _sources.TryAdd(resolved, SourceOf(includeSource.Trim(), includingFile, resolved));
                WalkFile(resolved, included, context, route, merging);
                return included;
            }

            Report(new UnresolvedInclude(includingFile, includeSource.Trim(), reason));
            return null;
        }

        /// <summary>
        /// The source an include's file comes from: a link where a link supplied it, the theme's own where the include is
        /// rooted at its base directory, else that of the file it is written in, which it is relative to.
        /// </summary>
        private string SourceOf(string include, string includingFile, string resolved)
        {
            if (source.Links?.FirstOrDefault(link => Path.GetFullPath(link.Value) == resolved).Key is { } linked)
            {
                return $"link {linked}";
            }

            bool rooted = include.StartsWith('/') || include.StartsWith("avares://", StringComparison.OrdinalIgnoreCase);
            return rooted ? OwnSource : _sources[includingFile];
        }

        /// <summary>
        /// One definition for each element and variant it is walked under, however often its file is included, so
        /// that a key two variants reach through one walk is one definition to both, and through two walks two.
        /// </summary>
        private ResourceDefinition DefinitionOf(XElement element, string file, VariantId? context)
        {
            if (!_definitions.TryGetValue((element, context?.Key ?? string.Empty), out ResourceDefinition? definition))
            {
                definition = new ResourceDefinition(ThemeDefinitionScanner.ValueOf(element), file, new XElement(element))
                {
                    Line = ((IXmlLineInfo)element).HasLineInfo() ? ((IXmlLineInfo)element).LineNumber : 0,
                };
                _definitions[(element, context?.Key ?? string.Empty)] = definition;
                if (ThemeReads.IsScoped(element))
                {
                    _scoped.Add(definition);
                }
            }

            return definition;
        }

        /// <summary>A provider's declared value: a colour literal, an alias to another key, or opaque.</summary>
        private static ResourceValue ProvidedValue(string? literal)
        {
            if (string.IsNullOrWhiteSpace(literal))
            {
                return new ResourceValue.Opaque();
            }

            return AuditColor.TryParse(literal, out AuditColor color)
                ? new ResourceValue.ColorLiteral(color)
                : new ResourceValue.Alias(literal.Trim());
        }

        private VariantId Register(string key, XElement declaringElement)
        {
            if (!_variants.TryGetValue(key, out VariantId? variant))
            {
                variant = new VariantId(key, ThemeVariant.DisplayNameOf(key), NamespacesOf(key, declaringElement));
                _variants[key] = variant;
            }

            return variant;
        }

        /// <summary>
        /// The namespace declarations a raw variant key needs: every <c>prefix:</c> inside a
        /// markup-extension key, resolved through the declaring element's scope.
        /// </summary>
        private static IReadOnlyDictionary<string, string> NamespacesOf(string key, XElement element)
        {
            Dictionary<string, string> namespaces = new(StringComparer.Ordinal);
            if (!key.StartsWith('{'))
            {
                return namespaces;
            }

            for (int i = 0; i < key.Length; i++)
            {
                if (key[i] != ':')
                {
                    continue;
                }

                int start = i;
                while (start > 0 && (char.IsLetterOrDigit(key[start - 1]) || key[start - 1] == '_'))
                {
                    start--;
                }

                if (start == i)
                {
                    continue;
                }

                string prefix = key[start..i];
                XNamespace? ns = element.GetNamespaceOfPrefix(prefix);
                if (ns is not null && !namespaces.ContainsKey(prefix))
                {
                    namespaces[prefix] = ns.NamespaceName;
                }
            }

            return namespaces;
        }

        /// <summary>
        /// One dictionary that merges files, as it is walked: the walk goes in the markup's order, which the list of files
        /// follows, and what it finds is put where <see cref="MergePlan"/> says once all of it is walked.
        /// </summary>
        private sealed class Merging(MergePlan plan, ResourceNode node)
        {
            private readonly Dictionary<XElement, ResourceNode> _themes = [];
            private readonly List<(int Rank, string Variant, ResourceNode Theme, List<ResourceNode> Merged)> _walked = [];
            private readonly List<(int Rank, ResourceNode Merged)> _merged = [];

            public MergePlan Plan { get; } = plan;

            /// <summary>The theme dictionary <paramref name="leader"/> is, which each one put with it is walked into.</summary>
            public ResourceNode ThemeAt(XElement leader, ResourceNode parent, string variant)
            {
                if (!_themes.TryGetValue(leader, out ResourceNode? theme))
                {
                    _themes[leader] = theme = new ResourceNode(parent, variant, builtAtOnce: false);
                }

                return theme;
            }

            /// <summary>Adds a merged dictionary.</summary>
            public void Add(XElement slot, ResourceNode merged) => _merged.Add((Plan.RankOf(slot), merged));

            /// <summary>Adds the merged dictionaries that the theme dictionary of <paramref name="rank"/> gives <paramref name="theme"/>.</summary>
            public void Add(int rank, string variant, ResourceNode theme, List<ResourceNode> merged) => _walked.Add((rank, variant, theme, merged));

            /// <summary>Puts every dictionary walked where the compiler puts it.</summary>
            public void Finish()
            {
                foreach ((_, string variant, ResourceNode theme, List<ResourceNode> merged) in _walked.OrderBy(walked => walked.Rank))
                {
                    node.Themes.TryAdd(variant, theme);
                    theme.Merged.AddRange(merged);
                }

                node.Merged.AddRange(_merged.OrderBy(merged => merged.Rank).Select(merged => merged.Merged));
            }
        }

        public WalkResult ToResult(ResourceNode entry, IReadOnlyList<ResourceNode> merges)
        {
            return new WalkResult([.. _variants.Values], entry, merges, _unresolved,
                                  [.. _files.Select(file => new SourcedFile(file, _sources[file]))], _reads, _entryUnresolved, _scoped, _dropped);
        }
    }
}
