using HomeControl.Art;
using HomeControl.Controls;
using HomeControl.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace HomeControl.Shell;

/// <summary>
/// The Add device guide: pick a brand, pick a device found on the network, give it what it still needs, and name it.
/// A device is only saved once the app has connected to it (or the user says to save it anyway). It also reconnects
/// a saved device that was paired again. Everything brand-specific comes from the driver.
/// </summary>
public sealed class AddDeviceGuide
{
    readonly DeviceHub hub;
    readonly ContentDialog dialog;
    readonly InfoBar error = new() { Severity = InfoBarSeverity.Error, IsClosable = false, Visibility = Visibility.Collapsed };
    readonly ContentPresenter page = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    readonly DeviceSession? reconnect; // opened for this one
    IDeviceDriver? driver;
    IReadOnlyList<DeviceSession> notHeard = [];
    CancellationTokenSource work = new();
    Action? primary, back;

    static Style Text(string name) => (Style)Application.Current.Resources[name];

    /// <param name="reconnect">A saved device that was paired again, or null to add a new one.</param>
    public AddDeviceGuide(DeviceHub hub, XamlRoot root, ElementTheme theme, DeviceSession? reconnect = null)
    {
        this.hub = hub;
        this.reconnect = reconnect;
        dialog = new ContentDialog
        {
            Style = Text("DefaultContentDialogStyle"), XamlRoot = root, RequestedTheme = theme, DefaultButton = ContentDialogButton.Primary,
            Content = new ScrollViewer
            {
                // The fixed width keeps the window from jumping between steps.
                Content = new StackPanel { Width = 440, Spacing = 12, Margin = new Thickness(0, 0, 12, 0), Children = { error, page } },
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            e.Cancel = true; // each step decides what comes next
            primary?.Invoke();
        };
        dialog.SecondaryButtonClick += (_, e) =>
        {
            e.Cancel = true;
            back?.Invoke();
        };
        dialog.Closed += (_, _) => work.Cancel();
    }

    public async Task ShowAsync()
    {
        if (reconnect != null)
        {
            driver = reconnect.Driver;
            Search();
        }
        else Brands();
        await dialog.ShowAsync();
    }

    // ------------------------------------------------------------ steps

    /// <summary>Shows a step. Leaving out a button's text hides it.</summary>
    void Step(string title, UIElement content, string? next = null, Action? onNext = null, string? previous = null, Action? onBack = null, string close = "Cancel")
    {
        work.Cancel(); // whatever the last step was waiting for
        work = new CancellationTokenSource();
        dialog.Title = title;
        page.Content = content;
        dialog.PrimaryButtonText = next ?? "";
        dialog.SecondaryButtonText = previous ?? "";
        dialog.CloseButtonText = close;
        (primary, back) = (onNext, onBack);
        Error(null);
        // What had the focus is gone, and it would land on Cancel: give it to the step's first control.
        page.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ReferenceEquals(page.Content, content) && page.IsLoaded && FocusManager.FindFirstFocusableElement(page) is Control first) first.Focus(FocusState.Programmatic);
        });
    }

    void Error(string? text, Button? action = null)
    {
        error.Message = text ?? "";
        error.ActionButton = action;
        error.IsOpen = text != null;
        error.Visibility = text != null ? Visibility.Visible : Visibility.Collapsed;
    }

    static TextBlock Say(string text, string style = "SecondaryText") => new() { Text = text, Style = Text(style), TextWrapping = TextWrapping.Wrap };

    static StackPanel Busy(string text) => new()
    {
        Spacing = 16, Padding = new Thickness(0, 28, 0, 28), HorizontalAlignment = HorizontalAlignment.Center,
        Children =
        {
            new ProgressRing { Width = 36, Height = 36, IsActive = true, HorizontalAlignment = HorizontalAlignment.Center },
            new TextBlock { Text = text, Style = Text("SecondaryText"), TextAlignment = TextAlignment.Center },
        },
    };

    /// <summary>A row to pick: icon, name, a line under it, and a button or a word on the right.</summary>
    static Button Row(string kind, string name, string detail, string? action, Action? click, bool accent = false)
    {
        var icon = DeviceLook.Icon(kind);
        icon.Width = icon.Height = 20;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = name, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 },
            },
        };
        Grid.SetColumn(texts, 1);
        var right = new TextBlock { Text = action ?? "", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        if (accent) right.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        Grid.SetColumn(right, 2);
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(14, 10, 14, 10), IsEnabled = click != null,
            Content = new Grid
            {
                ColumnSpacing = 14,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                    new ColumnDefinition { Width = GridLength.Auto },
                },
                Children = { icon, texts, right },
            },
        };
        AutomationProperties.SetName(button, $"{(action == null || click == null ? "" : action + " ")}{name}, {detail}");
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    void Brands()
    {
        var list = new StackPanel { Spacing = 8, Children = { Say("What do you want to add?") } };
        foreach (var d in hub.Drivers.Where(d => d.About.Length > 0))
            list.Children.Add(Row(d.Kind, d.Name, d.Unproven ? d.About + ". New: not yet tried with a real device" : d.About, "›", () =>
            {
                driver = d;
                Search();
            }));
        Step("Add a device", list);
    }

    string SearchTitle => reconnect != null ? $"Reconnect {reconnect.Name}" : $"Add a {driver!.Name} device";

    /// <summary>Back from the first step of a brand: to the list of brands, unless it was opened for one device.</summary>
    (string?, Action?) ToBrands => reconnect == null ? ("Back", Brands) : (null, null);

    async void Search()
    {
        var (previous, onBack) = ToBrands;
        Step(SearchTitle, Busy($"Looking for {driver!.Name} devices on your network…\nThis takes up to 10 seconds."), previous: previous, onBack: onBack);
        var ct = work.Token;
        try
        {
            var result = await hub.SearchAsync(driver, ct);
            if (!ct.IsCancellationRequested) Results(result);
        }
        catch (Exception e)
        {
            if (ct.IsCancellationRequested) return;
            Results(new([], [], []));
            Error("The search failed: " + LedException.Friendly(e));
        }
    }

    void Results(DeviceHub.SearchResult result)
    {
        notHeard = result.NotHeard;
        var list = new StackPanel { Spacing = 8 };
        // What can be added first, the likeliest match on top when reconnecting.
        // The device itself counts as well: it may have kept its ID, and only lack its key.
        var usable = result.Devices.Where(c => (c.Saved == null || c.Saved == reconnect) && c.Found.Problem == null)
            .OrderByDescending(c => (c.Saved ?? c.Was) is { } s && (reconnect == null || s == reconnect)).ToList();
        if (usable.Count > 0)
            list.Children.Add(Say(reconnect != null ? "Pairing a device again gives it a new ID and key. Which one is it?"
                : usable.Count == 1 ? "Found one device:" : $"Found {usable.Count} devices:"));
        else
        {
            list.Children.Add(Say(result.Devices.Any(c => c.Saved != null) ? "No new devices answered." : "No devices answered.", "BodyStrongTextBlockStyle"));
            list.Children.Add(Say(driver!.SearchTips));
        }
        foreach (var c in usable)
        {
            var was = reconnect ?? c.Was;
            string detail = c.Found.Address + (c.Saved != null ? " \u00B7 has the same ID as before" : c.Was != null ? $" · probably {c.Was.Name}, paired again" : $" · {c.Found.HardwareId}");
            list.Children.Add(Row(c.Found.Kind, c.Saved?.Name ?? NameOf(c.Found), detail, was != null ? "Reconnect" : "Add", () => Pick(c.Found, was), accent: true));
        }
        foreach (var c in result.Devices.Where(c => c.Saved == null && c.Found.Problem != null))
            list.Children.Add(Row(c.Found.Kind, NameOf(c.Found), $"{c.Found.Address} · {c.Found.Problem}", null, null));
        if (reconnect == null)
            foreach (var c in result.Devices.Where(c => c.Saved != null))
                list.Children.Add(Row(c.Saved!.Kind, c.Saved.Name, c.Found.Address, "Already added", null));
        if (result.Moved.Count > 0)
            list.Children.Add(Say($"Updated the address of {string.Join(", ", result.Moved.Select(m => m.Name))}."));

        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(-12, 0, 0, 0) };
        links.Children.Add(Link("Search again", Search));
        if (driver!.AddByHand is { } kind)
            links.Children.Add(Link("Enter its details yourself", () => Details(new DeviceRecord { Driver = driver.Id, Kind = kind }, reconnect, byHand: true)));
        list.Children.Add(links);

        var (previous, onBack) = ToBrands;
        Step(SearchTitle, list, previous: previous, onBack: onBack);
    }

    static HyperlinkButton Link(string text, Action click)
    {
        var b = new HyperlinkButton { Content = text };
        b.Click += (_, _) => click();
        return b;
    }

    string NameOf(FoundDevice f) => f.Name.Length > 0 ? f.Name : f.Needs != null ? driver!.Name + " device" : new DeviceRecord { Driver = f.Driver, Kind = f.Kind }.DisplayName;

    void Pick(FoundDevice found, DeviceSession? was)
    {
        if (found.Needs != null) Details(found.ToRecord(), was, byHand: false);
        else Pair(found);
    }

    /// <summary>A device that needs nothing from the user.</summary>
    async void Pair(FoundDevice found)
    {
        Step(SearchTitle, Busy($"Pairing with {NameOf(found)}…"));
        var ct = work.Token;
        try
        {
            var record = await Task.Run(() => driver!.AddAsync(found, ct), ct);
            var state = await hub.TryAsync(record, ct);
            if (!ct.IsCancellationRequested) Save(record, null, state);
        }
        catch (Exception e)
        {
            if (ct.IsCancellationRequested) return;
            Step(SearchTitle, Say(driver!.SearchTips), "Try again", () => Pair(found), "Back", Search);
            Error(LedException.Friendly(e));
        }
    }

    // ------------------------------------------------------------ what the device still needs

    void Details(DeviceRecord record, DeviceSession? was, bool byHand)
    {
        var form = new StackPanel { Spacing = 14 };
        var fields = driver!.Details;
        if (!byHand) form.Children.Add(Say($"{driver.Name} device at {record.Address}. It needs {string.Join(" and ", fields.Where(f => f.Secret).Select(f => "its " + DetailBox.Lower(f.Name)))} before this PC can control it."));

        // Which one it is, when a saved device could have come back with a new ID.
        ComboBox? which = null;
        if (reconnect == null && driver.PairingChangesId && notHeard.Count > 0)
        {
            which = new ComboBox { Header = "This is", HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(which, "This is");
            which.Items.Add(new ComboBoxItem { Content = "A new device" });
            foreach (var s in notHeard) which.Items.Add(new ComboBoxItem { Content = $"{s.Name}, paired again", Tag = s });
            which.SelectedItem = which.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag == was) ?? which.Items[0];
            form.Children.Add(which);
        }

        var boxes = new List<DetailBox>();
        if (byHand)
            foreach (var f in fields.Where(f => !f.Secret))
            {
                var box = new DetailBox(f, was?.Record.GetDetail(f.Key) ?? "", header: true);
                boxes.Add(box);
                form.Children.Add(box.Input);
            }

        // The secrets: from the brand's account, or typed in.
        var typed = fields.Where(f => f.Secret).Select(f => new DetailBox(f, "", header: true)).ToList();
        var typedPanel = new StackPanel { Spacing = 14 };
        foreach (var b in typed) typedPanel.Children.Add(b.Input);
        var lookup = typed.Count > 0 ? driver.Lookup : null;
        var account = new List<DetailBox>();
        RadioButtons? how = null;
        if (lookup != null)
        {
            string secret = DetailBox.Lower(typed[0].Field.Name);
            how = new RadioButtons { Header = typed[0].Field.Name, Items = { $"Get it with my {lookup.Account}", $"I have the {secret}" }, SelectedIndex = 0 };
            AutomationProperties.SetName(how, typed[0].Field.Name);
            var accountPanel = AccountPanel(lookup, account);
            form.Children.Add(how);
            form.Children.Add(accountPanel);
            form.Children.Add(typedPanel);
            void ShowPanels()
            {
                accountPanel.Visibility = how.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
                typedPanel.Visibility = how.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            how.SelectionChanged += (_, _) => ShowPanels();
            ShowPanels();
        }
        else form.Children.Add(typedPanel);

        string title = was != null ? $"Reconnect {was.Name}" : SearchTitle;
        void Show() => Step(title, form, "Connect", Connect, "Back", Search);

        async void Connect()
        {
            bool ask = lookup != null && how!.SelectedIndex == 0;
            foreach (var b in boxes.Concat(ask ? account : typed))
                if (b.Problem is { } problem)
                {
                    Error(problem);
                    return;
                }
            foreach (var b in boxes) b.Store(record.SetDetail);
            var target = reconnect ?? (which?.SelectedItem as ComboBoxItem)?.Tag as DeviceSession;
            // Some brands only tell their ID once they're read, so this is checked again after that.
            bool AlreadyHere()
            {
                if (record.HardwareId.Length == 0
                    || hub.Sessions.FirstOrDefault(s => s != target && s.Record.Driver == record.Driver && s.Record.HardwareId == record.HardwareId) is not { } same) return false;
                Error($"That's {same.Name}, which is already added.");
                return true;
            }
            if (AlreadyHere()) return;

            bool hasSecret = !ask;
            try
            {
                if (ask)
                {
                    foreach (var b in account) b.Store(lookup!.SetField);
                    Step(title, Busy($"Asking {driver.Name} for the key…"));
                    var asking = work.Token;
                    await Task.Run(() => lookup!.FillAsync(record, asking), asking);
                    if (asking.IsCancellationRequested) return;
                    hasSecret = true;
                }
                else foreach (var b in typed) b.Store(record.SetDetail);

                Step(title, Busy("Connecting to the device…"));
                var ct = work.Token;
                var state = await hub.TryAsync(record, ct);
                if (ct.IsCancellationRequested) return;
                if (byHand && hub.Sessions.Any(s => s != target && s.Record.Driver == record.Driver && s.Record.HardwareId == record.HardwareId))
                {
                    Show();
                    AlreadyHere();
                    record.HardwareId = ""; // another address gets another answer
                    return;
                }
                Save(record, target, state);
            }
            catch (OperationCanceledException)
            {
                // closed while it was waiting
            }
            catch (Exception e)
            {
                Show(); // with everything still filled in
                Button? anyway = null;
                if (hasSecret && record.HardwareId.Length > 0)
                {
                    // It may only be off or out of reach right now.
                    anyway = new Button { Content = "Save anyway" };
                    anyway.Click += (_, _) => Save(record, target, null);
                }
                Error(LedException.Friendly(e), anyway);
            }
        }

        Show();
    }

    /// <summary>The brand account's details, or a line saying the saved one is used.</summary>
    static StackPanel AccountPanel(IDetailLookup lookup, List<DetailBox> boxes)
    {
        var fields = new StackPanel { Spacing = 14 };
        foreach (var f in lookup.Fields)
        {
            var box = new DetailBox(f, lookup.GetField(f.Key), header: true);
            boxes.Add(box);
            fields.Children.Add(box.Input);
        }
        var steps = new StackPanel { Spacing = 8 };
        for (int i = 0; i < lookup.Steps.Count; i++) steps.Children.Add(Say($"{i + 1}. {lookup.Steps[i]}"));
        fields.Children.Add(new Expander
        {
            Header = "I don't have one yet", Content = steps,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        });

        var panel = new StackPanel { Spacing = 12 };
        if (lookup.Ready)
        {
            fields.Visibility = Visibility.Collapsed;
            var change = new HyperlinkButton { Content = "Use another account", Margin = new Thickness(-12, -8, 0, 0) };
            change.Click += (_, _) =>
            {
                fields.Visibility = Visibility.Visible;
                change.Visibility = Visibility.Collapsed;
            };
            panel.Children.Add(Say("Uses the account saved in Settings. It's contacted once, only to get the key."));
            panel.Children.Add(change);
        }
        else panel.Children.Add(Say("The account is contacted once, only to get the key. After that, this PC talks to the device directly."));
        panel.Children.Add(fields);
        return panel;
    }

    // ------------------------------------------------------------ done

    /// <param name="state">What it answered, or null when it's saved without having been reached.</param>
    void Save(DeviceRecord record, DeviceSession? was, DeviceState? state)
    {
        DeviceSession? session;
        try
        {
            if (was != null)
            {
                hub.Replace(was, record);
                session = was;
            }
            else session = hub.Add(record);
        }
        catch (Exception e)
        {
            Step(SearchTitle, Say("Nothing was changed."), "Try again", () => Save(record, was, state), "Back", Search);
            Error("Couldn't save it: " + e.Message);
            return;
        }
        Done(session!, was != null, state);
    }

    void Done(DeviceSession session, bool again, DeviceState? state)
    {
        string now = state == null ? "Saved. Home Control keeps trying to reach it." : session.Kind switch
        {
            Kinds.Light => "Connected. It's now: " + DetailBox.Lower(LightMap.FromDevice(state).Describe()) + ".",
            Kinds.Climate => "Connected. It's now: " + DetailBox.Lower(new ClimateState(state).Describe()) + ".",
            _ => "Connected.",
        };
        if (session.Driver.Unproven) now += $" Support for {session.Driver.Name} is new: if something is off, please report it on GitHub.";
        var mark = new FontIcon
        {
            Glyph = state == null ? "" : "", FontSize = 28, HorizontalAlignment = HorizontalAlignment.Left,
            Foreground = (Brush)Application.Current.Resources[state == null ? "TextFillColorSecondaryBrush" : "SystemFillColorSuccessBrush"],
        };
        var name = new TextBox { Header = "Name", Text = session.Record.Name, PlaceholderText = "For example, Bedroom" };
        AutomationProperties.SetName(name, "Name");
        void Rename()
        {
            if (name.Text.Trim().Length > 0 && name.Text.Trim() != session.Record.Name) hub.Rename(session, name.Text);
        }
        Step(again ? $"{session.Name} is reconnected" : "Device added", new StackPanel { Spacing = 14, Children = { mark, Say(now), name } },
            "Done", () =>
            {
                Rename();
                dialog.Hide();
            },
            reconnect == null ? "Add another" : null, () =>
            {
                Rename();
                Brands();
            }, close: "");
        name.Loaded += (_, _) =>
        {
            name.Focus(FocusState.Programmatic);
            name.SelectAll();
        };
    }
}
