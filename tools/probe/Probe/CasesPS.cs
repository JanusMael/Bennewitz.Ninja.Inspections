using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace FpProbe6;

// Which property a style's selector asks about, for BNXQ1010, and which Command may start rows disabled. Every row theme
// clears the rows' Background, so a style that picks every row, or none, is what decides. A case ending in "c" is a control.

/// <summary>An attached On of its own, beside <see cref="Flags"/>'s, which no row sets.</summary>
public static class OtherFlags
{
    public static readonly AttachedProperty<bool> OnProperty = AvaloniaProperty.RegisterAttached<Control, bool>("On", typeof(OtherFlags));

    public static bool GetOn(Control control) => control.GetValue(OnProperty);

    public static void SetOn(Control control, bool value) => control.SetValue(OnProperty, value);
}

/// <summary>A class whose field holds <see cref="Flags"/>'s own On.</summary>
public static class FlagsAlias
{
    public static readonly AttachedProperty<bool> OnProperty = Flags.OnProperty;

    public static bool GetOn(Control control) => control.GetValue(OnProperty);

    public static void SetOn(Control control, bool value) => control.SetValue(OnProperty, value);
}

/// <summary>A command that can never execute.</summary>
public sealed class NeverCommand : ICommand
{
    public static NeverCommand Instance { get; } = new();

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => false;

    public void Execute(object? parameter)
    {
    }
}

internal static partial class Cases
{
    private const string BoundOnPS = "<Setter Property=\"p:Flags.On\" Value=\"{Binding NotFlag}\"/>";

    private static string PaintingPS(string selector) =>
        "<Style Selector=\"" + selector + "\"><Setter Property=\"Background\" Value=\"Transparent\"/></Style>";

    private const string NeverKeysPS =
        "<ListBox.KeyBindings><KeyBinding Gesture=\"F5\" Command=\"{x:Static p:NeverCommand.Instance}\"/></ListBox.KeyBindings>";

    public static readonly Case[] AllPS =
    [
        C("PS01", "the theme binds p:Flags.On to each item's NotFlag, false; ^[(p|OtherFlags.On)=False] paints, another property, false on every row",
            List(RowTheme(BoundOnPS + PaintingPS("^[(p|OtherFlags.On)=False]")), Plain)),
        C("PS02", "PS01 asking for (p|OtherFlags.On)=True, which is true of no row",
            List(RowTheme(BoundOnPS + PaintingPS("^[(p|OtherFlags.On)=True]")), Plain)),
        C("PS03", "PS01 asking for (p|FlagsAlias.On)=True, a class whose field holds Flags' own On",
            List(RowTheme(BoundOnPS + PaintingPS("^[(p|FlagsAlias.On)=True]")), Plain)),
        C("PS03c", "control: PS03 asking for (p|Flags.On)=True",
            List(RowTheme(BoundOnPS + PaintingPS("^[(p|Flags.On)=True]")), Plain)),
        C("PS04", "^:disabled paints, and the list holds a KeyBinding whose command can never execute",
            List(RowTheme(PaintingPS("^:disabled")) + NeverKeysPS, Plain)),
        C("PS04c", "control: ^:disabled paints, and a Button with that command holds the list",
            """
            <Button xmlns="https://github.com/avaloniaui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:p="clr-namespace:FpProbe6;assembly=FpProbe6"
                    Width="320" Height="220" Command="{x:Static p:NeverCommand.Instance}">
              <ListBox Name="Inner" Width="300" Height="200" ItemsSource="{Binding Rows}">
                THEME
                <ListBox.ItemTemplate><DataTemplate>LABEL</DataTemplate></ListBox.ItemTemplate>
              </ListBox>
            </Button>
            """.Replace("THEME", RowTheme(PaintingPS("^:disabled"))).Replace("LABEL", Label)),
    ];
}
