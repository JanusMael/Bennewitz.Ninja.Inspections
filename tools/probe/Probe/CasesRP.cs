namespace FpProbe6;

// What a row's automation peer reads of its own template. Avalonia 12.1.3's ContentControlAutomationPeer names a row by
// what ContentControl.Presenter shows, which ContentControl.RegisterContentPresenter makes the presenter named
// PART_ContentPresenter, else by the ToString() of its Content. The items write no ToString(), so a row named by its type's
// full name fell to it. A case ending in "c" is a control.
internal static partial class Cases
{
    private const string TakesBoth = "Content=\"{TemplateBinding Content}\" ContentTemplate=\"{TemplateBinding ContentTemplate}\"";

    /// <summary>A row theme of <paramref name="target"/>, BasedOn nothing, whose template is <paramref name="content"/>.</summary>
    private static string RowTemplateRP(string content, string setters = "", string host = "ListBox", string target = "ListBoxItem") =>
        "<" + host + ".ItemContainerTheme><ControlTheme TargetType=\"" + target + "\">" + setters
        + "<Setter Property=\"Template\"><ControlTemplate>" + content + "</ControlTemplate></Setter></ControlTheme></" + host + ".ItemContainerTheme>";

    /// <summary>A list whose item template's root is a TextBlock of the label, which names the rows wherever it is read.</summary>
    private static string ListRP(string fragment, string host = "ListBox") => With16(Hosted16(host, string.Empty, fragment, Plain13));

    /// <summary>A row template whose presenter, named for the peer, takes the item and <paramref name="attributes"/>, and holds <paramref name="held"/>.</summary>
    private static string NamedPresenterRP(string attributes, string held = "") =>
        "<ContentPresenter Name=\"PART_ContentPresenter\" " + attributes + ">" + held + "</ContentPresenter>";

    public static readonly Case[] AllRP =
    [
        C("RP01c", "control: a row template whose presenter is PART_ContentPresenter and takes both",
            ListRP(RowTemplateRP(NamedPresenterRP(TakesBoth)))),
        C("RP01", "the same presenter named Other", ListRP(RowTemplateRP("<ContentPresenter Name=\"Other\" " + TakesBoth + "/>"))),
        C("RP02", "the same presenter, named, in a Border of the template",
            ListRP(RowTemplateRP("<Border>" + NamedPresenterRP(TakesBoth) + "</Border>"))),
        C("RP03", "a ContentControl that takes both, whose own inline template names a PART_ContentPresenter",
            ListRP(RowTemplateRP("<ContentControl " + TakesBoth + "><ContentControl.Template><ControlTemplate>" + NamedPresenterRP(TakesBoth)
                                 + "</ControlTemplate></ContentControl.Template></ContentControl>"))),
        C("RP04", "the named presenter sets no Content", ListRP(RowTemplateRP(NamedPresenterRP(string.Empty)))),
        C("RP05", "the named presenter takes the Content and no ContentTemplate",
            ListRP(RowTemplateRP(NamedPresenterRP("Content=\"{TemplateBinding Content}\"")))),
        C("RP05b", "the same, the list's DataTemplates holding one for p:Row with a TextBlock root",
            ListRP(RowTemplateRP(NamedPresenterRP("Content=\"{TemplateBinding Content}\""))
                   + "<ListBox.DataTemplates><DataTemplate DataType=\"p:Row\">" + QRowText + "</DataTemplate></ListBox.DataTemplates>")),
        C("RP06", "the named presenter has a ContentTemplate of its own with a StackPanel root",
            ListRP(RowTemplateRP(NamedPresenterRP("Content=\"{TemplateBinding Content}\"",
                "<ContentPresenter.ContentTemplate><DataTemplate x:DataType=\"p:Row\">" + UnnamedRoot + "</DataTemplate></ContentPresenter.ContentTemplate>")))),
        C("RP06b", "the same with a TextBlock root",
            ListRP(RowTemplateRP(NamedPresenterRP("Content=\"{TemplateBinding Content}\"",
                "<ContentPresenter.ContentTemplate><DataTemplate x:DataType=\"p:Row\">" + QRowText + "</DataTemplate></ContentPresenter.ContentTemplate>")))),
        C("RP07", "the named presenter holds a Border as markup content", ListRP(RowTemplateRP(NamedPresenterRP(string.Empty, "<Border Height=\"10\"/>")))),
        C("RP07b", "the named presenter holds a TextBlock with a literal text as markup content",
            ListRP(RowTemplateRP(NamedPresenterRP(string.Empty, "<TextBlock Text=\"Held\"/>")))),
        C("RP08", "a Border named PART_ContentPresenter around a presenter with no name",
            ListRP(RowTemplateRP("<Border Name=\"PART_ContentPresenter\"><ContentPresenter " + TakesBoth + "/></Border>"))),
        C("RP09", "a presenter with no name whose markup content is a presenter named PART_ContentPresenter that takes both",
            ListRP(RowTemplateRP("<ContentPresenter>" + NamedPresenterRP(TakesBoth) + "</ContentPresenter>"))),
        C("RP10", "a row theme BasedOn nothing that sets no template", ListRP("<ListBox.ItemContainerTheme><ControlTheme TargetType=\"ListBoxItem\">"
            + FocusFalse + "</ControlTheme></ListBox.ItemContainerTheme>")),
        C("RP11", "tabs: a tab theme BasedOn nothing that sets no template", ListRP("<TabControl.ItemContainerTheme><ControlTheme TargetType=\"TabItem\">"
            + FocusFalse + "</ControlTheme></TabControl.ItemContainerTheme>", "TabControl")),
        C("RP12", "tabs: the named presenter takes the Header and the HeaderTemplate",
            ListRP(RowTemplateRP(NamedPresenterRP("Content=\"{TemplateBinding Header}\" ContentTemplate=\"{TemplateBinding HeaderTemplate}\""),
                string.Empty, "TabControl", "TabItem"), "TabControl")),
        C("RP13", "the named presenter takes the Content by a binding to the templated parent, and the ContentTemplate after an owner",
            ListRP(RowTemplateRP(NamedPresenterRP("Content=\"{Binding Content, RelativeSource={RelativeSource TemplatedParent}}\" "
                                                 + "ContentTemplate=\"{TemplateBinding ContentControl.ContentTemplate}\"")))),
        C("RP14", "no ItemTemplate but a DisplayMemberBinding; the row template's presenter is named Other",
            With16(Hosted16("ListBox", string.Empty, RowTemplateRP("<ContentPresenter Name=\"Other\" " + TakesBoth + "/>"), Plain13))
                .Replace("<ListBox.ItemTemplate><DataTemplate x:DataType=\"p:Row\">" + Plain13 + "</DataTemplate></ListBox.ItemTemplate>",
                    "<ListBox.DisplayMemberBinding><Binding Path=\"Label\" x:DataType=\"p:Row\"/></ListBox.DisplayMemberBinding>")),
        C("RP15", "a Style in the row template gives the named presenter a ContentTemplate with a StackPanel root",
            ListRP(RowTemplateRP("<Border><Border.Styles><Style Selector=\"ContentPresenter\"><Setter Property=\"ContentTemplate\"><DataTemplate x:DataType=\"p:Row\">"
                                 + UnnamedRoot + "</DataTemplate></Setter></Style></Border.Styles>" + NamedPresenterRP("Content=\"{TemplateBinding Content}\"") + "</Border>"))),
        C("RP16", "with the item template, a ListBoxItem Style sets Content to the label",
            ListRP("<ListBox.Styles><Style Selector=\"ListBoxItem\" x:DataType=\"p:Row\"><Setter Property=\"Content\" Value=\"{Binding Label}\"/></Style></ListBox.Styles>")),
        C("RP17", "with the item template, a ListBoxItem Style sets a ContentTemplate with a StackPanel root",
            ListRP("<ListBox.Styles><Style Selector=\"ListBoxItem\"><Setter Property=\"ContentTemplate\"><DataTemplate x:DataType=\"p:Row\">"
                   + UnnamedRoot + "</DataTemplate></Setter></Style></ListBox.Styles>")),
        C("RP18", "the item template is for p:Vm, which the items are not, and no data template matches them",
            With16(Hosted16("ListBox", string.Empty, string.Empty, Plain13)).Replace("<DataTemplate x:DataType=\"p:Row\">", "<DataTemplate DataType=\"p:Vm\" x:DataType=\"p:Row\">")),
        C("RP19", "the named presenter holds a TextBlock whose Text is a TemplateBinding to the row's Tag, which the theme sets",
            ListRP(RowTemplateRP(NamedPresenterRP(string.Empty, "<TextBlock Text=\"{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}\"/>"),
                "<Setter Property=\"Tag\" Value=\"Tagged\"/>"))),
    ];
}
