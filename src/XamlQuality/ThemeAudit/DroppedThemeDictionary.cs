namespace Bennewitz.Ninja.XamlQuality.ThemeAudit;

/// <summary>
/// A theme dictionary the XAML compiler drops without a word, with every key it holds: one a dictionary that merges files by
/// <c>MergeResourceInclude</c> holds, itself or by a merged file, after another for the same variant, and that is no inline
/// one, whose entries the compiler adds to the first.
/// </summary>
/// <param name="SourceFile">The file it is written in.</param>
/// <param name="Line">Its line there.</param>
/// <param name="Variant">The display name of the variant it is keyed for.</param>
/// <param name="Source">The <c>Source</c> it includes, or the element's name where it is no include.</param>
public sealed record DroppedThemeDictionary(string SourceFile, int Line, string Variant, string Source);
