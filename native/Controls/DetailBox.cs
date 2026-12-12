using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace HomeControl.Controls;

/// <summary>
/// The input for one <see cref="DetailField"/>: a list, a text box, or a password box that never shows what's saved.
/// </summary>
public sealed class DetailBox
{
    readonly Func<string> value;
    readonly bool saved;

    public DetailField Field { get; }
    public FrameworkElement Input { get; }
    public string Value => value();

    /// <param name="current">What's saved now, or "".</param>
    /// <param name="header">Puts the field's name above the input, for forms without a label beside it.</param>
    public DetailBox(DetailField field, string current, bool header = false)
    {
        Field = field;
        saved = current.Length > 0;
        object? name = header ? field.Name : null;
        if (field.Options.Count > 0)
        {
            var box = new ComboBox { Header = name };
            foreach (var o in field.Options) box.Items.Add(new ComboBoxItem { Content = o.Name, Tag = o.Value });
            // A value this version doesn't list is kept, not replaced.
            if (saved && field.Options.All(o => o.Value != current)) box.Items.Add(new ComboBoxItem { Content = current, Tag = current });
            box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? box.Items[0];
            value = () => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            Input = box;
        }
        else if (field.Secret)
        {
            var box = new PasswordBox { Header = name, PlaceholderText = saved ? "Saved. Leave blank to keep it." : "" };
            value = () => box.Password.Trim();
            Input = box;
        }
        else
        {
            var box = new TextBox { Header = name, Text = current };
            value = () => box.Text.Trim();
            Input = box;
        }
        Input.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(Input, field.Name);
        if (field.Description.Length > 0) AutomationProperties.SetHelpText(Input, field.Description);
    }

    /// <summary>What's wrong with it, as a sentence for the user, or null.</summary>
    public string? Problem => Field.Check(Value) ?? (Field.Secret && !saved && Value.Length == 0 ? $"Enter the {Lower(Field.Name)}." : null);

    /// <summary>Saves the value. A secret left blank keeps what's saved.</summary>
    public void Store(Action<string, string> set)
    {
        if (!Field.Secret || Value.Length > 0) set(Field.Key, Value);
    }

    /// <summary>A name in the middle of a sentence: "local key", but still "IP address".</summary>
    public static string Lower(string name) => name.Length > 1 && char.IsUpper(name[1]) ? name : char.ToLower(name[0]) + name[1..];
}
