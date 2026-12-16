// What this library's surface promises. It declares no friend grant: the repository's
// AssemblyInfo.InternalsVisibleTo.cs grants every assembly the solution builds, ThemeAudit, the CLI
// face, and XamlQuality.Tests among them.
//
// ⛔ THE AUDIT SURFACE IS PUBLIC, AND HAS BEEN SINCE 2026.3.920. Whatever the intent, that is what
// shipped: 53 public top-level types under ThemeAudit/ against 7 internal. AuditRunner,
// AuditConfig, MarkdownReport, AuditResult, CompatOutcome, CompatHow, CompatEntry,
// ConsumerThemeFindings, UndefinedKeyFinding, ContrastFinding, ContrastStatus and the whole config
// surface are all reachable by any consumer, and Bennewitz.Ninja.DiffView binds to eleven of them.
//
// ⚠ NARROWING IT IS A BREAKING CHANGE. A published surface is a promise once someone binds to it,
// and one already has. Curating a smaller, deliberate audit API is still worth doing — but it is a
// major-version decision with a migration path, not a tidy-up, and the version to beat is
// 2026.3.920.
//
// Internal, and staying that way: NamedColors, XamlFiles, ResourceKeyScanner, ThemeGraphWalker,
// ResourceKey, VariantId, WalkResult, plans/00006's model of the lookup, ResourceNode,
// ResourceApplication and Found, and plans/00007's readings and check: ThemeRead, ReadHolder,
// ThemeReading, ReadReach, ThemeReads, ConsumerReading, ConsumerDefinition, ConsumerReference,
// SameValue, UnseenCheck and UnseenResult, with ConsumerScan's init properties Reading and
// NamesDirectories, ThemeInventory's Reading, ConsumerThemeFindings' UnseenExamined and UnseenRedefinition's ReadAt.
// ThemeAudit, the CLI face, reaches them through the grant.
//
// The test project asserts against the ported analysis directly, exactly as it did before the
// move — which is what makes those fourteen files evidence that the move changed no behaviour.

// The rules' surface is public as well, and as permanent: each IXamlRule, the scan model, and
// BNXQ1003's reading, TemplatePartRule.ReadParts with its six types, TemplatePartReading,
// ControlTemplateParts, TemplatePartLookup, TemplatePartOrigin, ThemeParts and DeclaredPart. The
// reading is public by plans/00002, so that a consumer's parts reference is the reading the rule
// checks rather than a second one; its names bind once a release carries them. Its step B adds four
// public ThemeAudit types, as permanent: OutputDrift and DriftState, the drift check a consumer's
// test shares with the tool, and PartsConfig and PartsRunner, the parts report's configuration and
// reading. Plans/00003 adds seven more, as permanent: RuntimeCheckPlan, RuntimeSetup, RuntimeLookup,
// RuntimeAnswer, RuntimeCheckResult, RuntimeDifference and RuntimeDifferenceKind, the runtime theme
// check's library half, which the source package Bennewitz.Ninja.XamlQuality.ThemeRuntime calls. A
// member added to them later is an init property, never a new positional parameter: an adopting
// project may compile an older source half against a newer library. Plans/00004 adds three init
// properties to the audit's ResourceValue records, as permanent: ColorLiteral.OpacityKey, and
// Alias.OpacityKey and Alias.FromColor, which record a brush's Opacity written as a resource's key
// and a brush's Color written as an alias. Its brand output adds, as permanent, the init property
// ResourceDefinition.Line, AuditConfig.Brand, and four types: BrandConfig and BrandFrame, a brand
// document's configuration, and BrandRunner and BrandResult, which fill one; a consumer's own program
// calls BrandRunner.Fill with the blocks only its code can render. Plans/00007 adds, as permanent,
// UnseenRedefinition, a key a consumer redefines that its theme's own reads never see, holding strings
// and numbers only, and the init properties ConsumerThemeFindings.Unseen and
// ConsumerThemeFindings.UnseenNotDecided; a member added to UnseenRedefinition later is an init
// property, never a new positional parameter. BNXQ1009 adds, as permanent, the enum AvaloniaTheme and
// the init property ItemContainerNameRule.Theme, by which a consumer's test states the theme its
// application loads where the scan does not show it. DroppedThemeDictionary, a theme dictionary the XAML
// compiler drops, is public and as permanent, with ThemeInventory.Dropped and the init property
// ConsumerScan.Dropped; a member added to it later is an init property.
