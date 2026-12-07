using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ObsidianDiary.App;

internal static class EnterKeyCommand
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<TextBox, ICommand?>(
            "Command",
            typeof(EnterKeyCommand));

    static EnterKeyCommand()
    {
        CommandProperty.Changed.AddClassHandler<TextBox>(OnCommandChanged);
    }

    public static void SetCommand(TextBox control, ICommand? value) =>
        control.SetValue(CommandProperty, value);

    public static ICommand? GetCommand(TextBox control) =>
        control.GetValue(CommandProperty);

    private static void OnCommandChanged(
        TextBox control,
        AvaloniaPropertyChangedEventArgs args)
    {
        control.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        if (args.NewValue is ICommand)
        {
            control.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        }
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox control
            || e.Key != Key.Enter
            || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return;
        }
        var command = GetCommand(control);
        if (command?.CanExecute(null) != true)
        {
            return;
        }
        e.Handled = true;
        command.Execute(null);
    }
}
