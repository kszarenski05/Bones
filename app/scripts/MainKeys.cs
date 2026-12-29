// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Keys of a person's own (2026-12-10): any menu line, any choice
/// of a menu's row, and any item of the right-hand panels can be given a
/// key. Three ways in: right-click the line or the item and choose Bind to a
/// key…; Keys at the head of the right-hand panels, after which every item
/// there wears a small + (or its key) and a click on one asks for its key;
/// and Preferences › Keys, which lists the keys given and the built-in ones,
/// and can pick a key first and then go and give it to an item. A key given
/// to something takes it from whatever had it, a built-in use included; a
/// built-in key can also be turned off, or moved to another key. Kept with
/// the preferences on this computer.
/// </summary>
public partial class Main
{
    /// <summary>What a key that has been turned off is given to.</summary>
    private const string KeyOff = "none";

    /// <summary>The keys given: a key as written ("Ctrl+K") and the item it is given to, or <see cref="KeyOff"/>.</summary>
    private readonly Dictionary<string, string> _keys = new();
    private KeyCatcher? _keyCatcher;
    private KeyBadges? _keyBadges;
    /// <summary>A key picked first, waiting to be given to the next item chosen; empty otherwise.</summary>
    private string _armedKey = "";
    /// <summary>Keys are being given to the items of the right-hand panels: a click on one asks for its key.</summary>
    private bool _bindingItems;
    private PanelContainer? _keyBanner;
    private Label _keyBannerWords = null!;
    private ConfirmationDialog? _keyWindow;
    private Label _keyWindowFor = null!, _keyWindowKey = null!, _keyWindowNote = null!;
    private string _keyWindowItem = "", _keyWindowChord = "";
    private PopupMenu? _bindMenu;
    private Button? _keysButton;

    /// <summary>An item a key can be given to: what it is called, what choosing it does, whether it can be chosen now, and its built-in key if it has one.</summary>
    private sealed record KeyItem(string Id, string Name, System.Action Do, bool Disabled, string BuiltIn);

    private void WireKeys()
    {
        _keyCatcher = new KeyCatcher { Name = "KeyCatcher", Seen = KeyOrClickSeen };
        AddChild(_keyCatcher);
        _keyBadges = new KeyBadges { Visible = false, Items = BadgesNow };
        AddChild(_keyBadges);
        _keysButton = new Button
        {
            Name = "KeysButton", Text = "Keys", Flat = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Give keys to the items of this panel: each then wears a small + (or the key it has); click one and press its key. Escape ends. A right-click on any item here, or on any menu line, gives that one a key at once; Preferences › Keys lists them all"),
        };
        Look.FontSize(_keysButton, 13);
        _keysButton.Pressed += () => SetBindingItems(!_bindingItems);
        _rightDock.AddToHeader(_keysButton);
    }

    // ---- Keys as written ---------------------------------------------------------------------

    /// <summary>A key press as written, as the engine writes it: "Ctrl+K", "F7", "Alt+Shift+Up". Empty for a key that cannot be given (the modifiers alone, Escape, Enter, Tab).</summary>
    private static string ChordOf(InputEventKey key)
    {
        if (key.Keycode is Key.None or Key.Ctrl or Key.Shift or Key.Alt or Key.Meta or Key.Capslock or Key.Numlock or Key.Escape or Key.Enter or Key.KpEnter or Key.Tab) return "";
        return OS.GetKeycodeString(key.GetKeycodeWithModifiers());
    }

    /// <summary>A built-in key as a menu line writes it ("Ctrl+,", "Page Down", "Del") as a key press is written; empty for what is not one key ("Ctrl+1–9").</summary>
    private static string BuiltInChord(string written)
    {
        string key = written.Trim();
        if (key.Length == 0 || key.Contains('–') || key.Contains(" to ")) return "";
        return key.Replace("Ctrl+,", "Ctrl+Comma").Replace("Page Down", "PageDown").Replace("Page Up", "PageUp").Replace("Del", "Delete").Replace("Deleteete", "Delete").Replace("Esc", "Escape").Replace("Escapeape", "Escape");
    }

    // ---- The items --------------------------------------------------------------------------

    /// <summary>Every item of the right-hand panels a key can be given to: its number, its name by its part and row, and its button.</summary>
    private List<(string Id, string Name, BaseButton Button)> PanelItems()
    {
        List<(string, string, BaseButton)> items = new();
        HashSet<string> seen = new();
        foreach ((string key, Part part) in RightParts)
        {
            if (part == null) continue;
            foreach (BaseButton button in EveryNodeUnder(part.Content).OfType<BaseButton>())
            {
                // Not the rows of a person's own (a feature's tick, a landmark's ✎), nor what opens a list or a palette of its own.
                if (button is ColorPickerButton or OptionButton or MenuButton || button.Name == "Shown" || button.Name == "Change") continue;
                string words = button is Button b && b.Text.Trim().Length > 0 ? b.Text.Trim() : button.Name.ToString().StartsWith("@") ? "" : button.Name.ToString();
                if (words.Length == 0) continue;
                string row = button.GetParent() is ChoiceRow choices ? choices.Name.ToString() : "";
                string id = $"panel:{key}/{row}/{words}";
                if (!seen.Add(id)) continue;
                items.Add((id, $"{part.Title} › {(row.Length > 0 && row != "Choices" ? row + " › " : "")}{words}", button));
            }
        }
        return items;
    }

    /// <summary>The item with this number as it stands now; null when it is not there (a menu line of another state of the window, a panel's item gone).</summary>
    private KeyItem? KeyItemOf(string id)
    {
        if (id.StartsWith("panel:"))
        {
            (string Id, string Name, BaseButton Button) item = PanelItems().FirstOrDefault(i => i.Id == id);
            if (item.Button == null) return null;
            BaseButton button = item.Button;
            return new KeyItem(id, item.Name, () => PressItem(button), button.Disabled, "");
        }
        MenuFindEntries();
        return _menuOptions.TryGetValue(id, out MenuOption? option) ? new KeyItem(id, option.Name, option.Do, option.Disabled, BuiltInChord(option.Key)) : null;
    }

    /// <summary>Press a panel's item as a click would.</summary>
    private static void PressItem(BaseButton button)
    {
        if (!IsInstanceValid(button) || button.Disabled) return;
        if (button.ToggleMode) button.ButtonPressed = !button.ButtonPressed;
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>The key given to an item; empty when it has none.</summary>
    private string KeyOf(string id) => _keys.FirstOrDefault(k => k.Value == id).Key ?? "";

    /// <summary>What a menu line shows as its key: the person's own for it; nothing when its built-in key has been turned off or given away; null to leave the built-in key.</summary>
    private string? KeyShownFor(string id, string builtIn)
    {
        string own = KeyOf(id);
        if (own.Length > 0) return own;
        string chord = BuiltInChord(builtIn);
        return chord.Length > 0 && _keys.ContainsKey(chord) ? "" : null;
    }

    // ---- Giving and taking keys --------------------------------------------------------------

    /// <summary>Give a key to an item: the item's earlier key of the person's own goes, and whatever the key was given to before loses it.</summary>
    private void GiveKey(string chord, string id)
    {
        if (chord.Length == 0 || id.Length == 0) return;
        foreach (string old in _keys.Where(k => k.Value == id && id != KeyOff).Select(k => k.Key).ToList()) _keys.Remove(old);
        _keys[chord] = id;
        KeysChanged();
    }

    private void TakeKey(string chord)
    {
        if (_keys.Remove(chord)) KeysChanged();
    }

    private void KeysChanged()
    {
        if (!_layoutLoading) SaveLayout();
        if (_prefsWindow is { Visible: true } && _prefsPart == PreferencePart.Keys)
            Callable.From(() => { if (_prefsWindow is { Visible: true } && _prefsPart == PreferencePart.Keys) ShowPreferencePart(PreferencePart.Keys); }).CallDeferred();
    }

    /// <summary>A key waits to be given away and this item was chosen: it takes the key. False when no key waits.</summary>
    private bool GiveArmedKeyTo(string id)
    {
        if (_armedKey.Length == 0) return false;
        string chord = _armedKey;
        _armedKey = "";
        GiveKey(chord, id);
        ShowKeyBanner();
        Notice($"{chord} is now the key for {KeyItemOf(id)?.Name ?? "that item"}.");
        return true;
    }

    private void SetBindingItems(bool on)
    {
        _bindingItems = on;
        if (!on) _armedKey = "";
        if (on) _rightDock.Collapsed = false;
        ShowKeyBanner();
    }

    private void ShowKeyBanner()
    {
        bool shown = _bindingItems || _armedKey.Length > 0;
        if (_keyBadges != null) _keyBadges.Visible = shown;
        if (_keysButton != null) _keysButton.Text = _bindingItems ? "Keys ✓" : "Keys";
        if (shown && _keyBanner == null)
        {
            _keyBanner = new PanelContainer { Name = "KeyBanner", TopLevel = true, ZIndex = 40, MouseFilter = Control.MouseFilterEnum.Ignore };
            StyleBoxFlat box = Look.Box(Look.Panel, 6, -1, Look.Accent);
            box.ContentMarginLeft = box.ContentMarginRight = 14;
            box.ContentMarginTop = box.ContentMarginBottom = 8;
            _keyBanner.AddThemeStyleboxOverride("panel", box);
            _keyBannerWords = new Label { Name = "Words", MouseFilter = Control.MouseFilterEnum.Ignore };
            Look.FontSize(_keyBannerWords, 14);
            _keyBanner.AddChild(_keyBannerWords);
            AddChild(_keyBanner);
        }
        if (_keyBanner == null) return;
        _keyBanner.Visible = shown;
        if (!shown) return;
        _keyBannerWords.Text = _armedKey.Length > 0
            ? $"Giving {_armedKey} away: choose a menu line, or click an item of the right-hand panels · Escape cancels"
            : "Giving keys: click an item of the right-hand panels (each wears + or its key), then press its key · Escape ends";
    }

    private void PollKeys()
    {
        if (_keyCatcher == null) return;
        // Asked first: last among the window's own parts.
        if (_keyCatcher.GetIndex() != GetChildCount() - 1) MoveChild(_keyCatcher, -1);
        if (_keyBanner is { Visible: true } && _viewArea != null)
        {
            _keyBanner.ResetSize();
            Rect2 room = _viewArea.GetGlobalRect();
            _keyBanner.Position = new Vector2(room.Position.X + (room.Size.X - _keyBanner.Size.X) * 0.5f, room.Position.Y + 8f);
        }
    }

    private IEnumerable<(Rect2 Rect, string Key)> BadgesNow()
    {
        foreach ((string id, _, BaseButton button) in PanelItems())
            if (button.IsVisibleInTree()) yield return (button.GetGlobalRect(), KeyOf(id));
    }

    // ---- Hearing keys and clicks ------------------------------------------------------------

    private bool TypingNow() => GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;

    /// <summary>The item of the right-hand panels at a spot of the window, if any: the one the pointer rests on, when the spot is on it.</summary>
    private (string Id, string Name, BaseButton Button)? PanelItemUnderPointer(Vector2 spot)
    {
        if (_rightDock.Collapsed || !_rightDock.GetGlobalRect().HasPoint(spot)) return null;
        for (Node? at = GetViewport().GuiGetHoveredControl(); at != null && at != this; at = at.GetParent())
        {
            if (at is not BaseButton button) continue;
            // A click that is not on what the pointer last rested on (a click made by a test, or by touch) is not this item's.
            if (!button.IsVisibleInTree() || !button.GetGlobalRect().HasPoint(spot)) return null;
            foreach ((string Id, string Name, BaseButton Button) item in PanelItems())
                if (item.Button == button) return item;
            return null;
        }
        return null;
    }

    private bool KeyOrClickSeen(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false } key:
                if ((_bindingItems || _armedKey.Length > 0) && key.Keycode == Key.Escape)
                {
                    SetBindingItems(false);
                    return true;
                }
                // F1 is the help on what is under the pointer, whatever has the keys, an open menu included (MainHelp.cs).
                if (IsHelpKey(key))
                {
                    Later(OpenHelpHere);
                    return true;
                }
                if (_keys.Count == 0 || TypingNow() || _bar.IsOpen) return false;
                string chord = ChordOf(key);
                if (chord.Length == 0 || !_keys.TryGetValue(chord, out string? id)) return false;
                // A study session's own keys (the numbers, the letters) come first while it asks; keys with Ctrl or Alt still work.
                if (_session != null && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed) return false;
                if (id != KeyOff && KeyItemOf(id) is { Disabled: false } item) Later(item.Do);
                return true;
            case InputEventMouseButton { Pressed: true } click when click.ButtonIndex is MouseButton.Left or MouseButton.Right:
                if (click.ButtonIndex == MouseButton.Left && !_bindingItems && _armedKey.Length == 0) return false;
                if (PanelItemUnderPointer(click.Position) is not { } under) return false;
                if (click.ButtonIndex == MouseButton.Right) OpenBindMenu(under.Id, click.Position);
                else if (!GiveArmedKeyTo(under.Id)) AskKeyFor(under.Id);
                return true;
        }
        return false;
    }

    // ---- Bind to a key… ---------------------------------------------------------------------

    /// <summary>The small menu of an item's key: give it one, or take the one it has.</summary>
    private void OpenBindMenu(string id, Vector2 at)
    {
        if (KeyItemOf(id) is not { } item) return;
        if (_bindMenu != null && IsInstanceValid(_bindMenu)) _bindMenu.QueueFree();
        _bindMenu = new PopupMenu { Name = "BindMenu" };
        string has = KeyOf(id);
        _bindMenu.AddItem(has.Length > 0 ? $"Change its key ({has})…" : "Bind to a key…", 1);
        Bones.Ui.Tips.Line(_bindMenu, 1, $"Give {item.Name} a key of your own: press the key, then Bind" + (item.BuiltIn.Length > 0 ? $". Its built-in key is {item.BuiltIn}" : ""));
        _bindMenu.AddItem("Remove its key", 2);
        Bones.Ui.Tips.Line(_bindMenu, 2, has.Length > 0 ? $"Take {has} from {item.Name}" : "It has no key of your own");
        _bindMenu.SetItemDisabled(_bindMenu.GetItemIndex(2), has.Length == 0);
        _bindMenu.AddItem("Manage keys…", 3);
        Bones.Ui.Tips.Line(_bindMenu, 3, "Preferences › Keys: every key you have given, and the built-in ones");
        _bindMenu.IdPressed += chosen =>
        {
            switch ((int)chosen)
            {
                case 1: AskKeyFor(id); break;
                case 2: TakeKey(has); break;
                case 3: OpenPreferences(PreferencePart.Keys); break;
            }
        };
        AddChild(_bindMenu);
        _bindMenu.Popup(new Rect2I(Mathf.RoundToInt(at.X), Mathf.RoundToInt(at.Y), 0, 0));
    }

    /// <summary>Ask for the key of an item; with no item, for a key to give away afterwards (Preferences › Keys › Pick a key…).</summary>
    private void AskKeyFor(string id)
    {
        KeyItem? item = id.Length > 0 ? KeyItemOf(id) : null;
        if (id.Length > 0 && item == null) return;
        if (_keyWindow == null)
        {
            _keyWindow = new ConfirmationDialog { Name = "KeyWindow", OkButtonText = "Bind", MinSize = new Vector2I(460, 0), Exclusive = true };
            VBoxContainer box = new();
            box.AddThemeConstantOverride("separation", 8);
            _keyWindowFor = new Label { Name = "For", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420f, 0f) };
            Look.FontSize(_keyWindowFor, 15);
            box.AddChild(_keyWindowFor);
            _keyWindowKey = new Label { Name = "Key", HorizontalAlignment = HorizontalAlignment.Center };
            Look.FontSize(_keyWindowKey, 22);
            Look.MakeStrong(_keyWindowKey);
            box.AddChild(_keyWindowKey);
            _keyWindowNote = new Label { Name = "Note", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420f, 0f) };
            Look.FontSize(_keyWindowNote, 13);
            _keyWindowNote.AddThemeColorOverride("font_color", Look.Quiet);
            box.AddChild(_keyWindowNote);
            _keyWindow.AddChild(box);
            _keyWindow.GetOkButton().FocusMode = Control.FocusModeEnum.None;
            _keyWindow.GetCancelButton().FocusMode = Control.FocusModeEnum.None;
            _keyWindow.GetOkButton().TooltipText = Bones.Ui.Tips.Text("Give the key shown (Enter does the same)");
            _keyWindow.GetCancelButton().TooltipText = Bones.Ui.Tips.Text("Close and change nothing (Escape)");
            _keyWindow.WindowInput += KeyWindowInput;
            _keyWindow.Confirmed += KeyWindowBind;
            AddChild(_keyWindow);
        }
        _keyWindowItem = id;
        _keyWindowChord = "";
        _keyWindow.Title = item != null ? "Bind to a key" : "Pick a key";
        _keyWindowFor.Text = item != null ? $"Press the key for:\n{item.Name}" : "Press the key to give away. You then choose the menu line or the panel's item that takes it.";
        ShowKeyWindowChord();
        _keyWindow.PopupCentered();
    }

    private void ShowKeyWindowChord()
    {
        string chord = _keyWindowChord;
        _keyWindowKey.Text = chord.Length > 0 ? chord : "…";
        _keyWindow!.GetOkButton().Disabled = chord.Length == 0;
        if (chord.Length == 0)
        {
            string has = _keyWindowItem.Length > 0 ? KeyOf(_keyWindowItem) : "";
            _keyWindowNote.Text = (has.Length > 0 ? $"Its key now: {has}. " : "") + "Any key, alone or with Ctrl, Alt or Shift; not Escape, Enter or Tab.";
            return;
        }
        _keyWindowNote.Text = KeyUseNow(chord, _keyWindowItem) is { Length: > 0 } use ? $"{chord} is now {use}: it moves here. Enter binds it; another key changes it." : "Enter binds it; another key changes it.";
    }

    /// <summary>What a key does now, in words, other than being the key of this item; empty when it is free.</summary>
    private string KeyUseNow(string chord, string forItem)
    {
        if (_keys.TryGetValue(chord, out string? id) && id != forItem && id != KeyOff) return "the key for " + (KeyItemOf(id)?.Name ?? "an item that is not there now");
        MenuFindEntries();
        KeyValuePair<string, MenuOption> builtIn = _menuOptions.FirstOrDefault(o => o.Key != forItem && BuiltInChord(o.Value.Key) == chord);
        return builtIn.Key != null && !_keys.ContainsKey(chord) ? "the built-in key for " + builtIn.Value.Name : "";
    }

    private void KeyWindowInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode is Key.Enter or Key.KpEnter)
        {
            if (_keyWindowChord.Length > 0)
            {
                _keyWindow!.Hide();
                KeyWindowBind();
            }
            _keyWindow!.SetInputAsHandled();
            return;
        }
        string chord = ChordOf(key);
        if (chord.Length == 0) return;
        _keyWindowChord = chord;
        ShowKeyWindowChord();
        _keyWindow!.SetInputAsHandled();
    }

    private void KeyWindowBind()
    {
        string chord = _keyWindowChord, id = _keyWindowItem;
        _keyWindowChord = "";
        if (chord.Length == 0) return;
        if (id.Length > 0)
        {
            GiveKey(chord, id);
            return;
        }
        // A key picked first: Preferences steps aside, and the next item chosen takes it.
        _armedKey = chord;
        _prefsWindow?.Hide();
        _rightDock.Collapsed = false;
        ShowKeyBanner();
    }

    // ---- Preferences › Keys ------------------------------------------------------------------

    private void KeysPage()
    {
        PageHeading("Keys", isNew: true);
        PageWords("KeysWords", "Give any menu line, any choice of a menu, or any item of the right-hand panels a key of your own. A right-click on it and Bind to a key… does it on the spot; Keys at the head of the right-hand panels puts a + on every item there. A key you give takes over from whatever had it.", quiet: true, above: 0);
        PageGap(8);
        Button pick = new()
        {
            Name = "PickKey", Text = "+ Pick a key, then choose its item…", FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text("Press a key first; Preferences then steps aside, and the next menu line you choose, or item of the right-hand panels you click, takes the key"),
        };
        Look.FontSize(pick, 14);
        pick.Pressed += () => AskKeyFor("");
        PageLine(pick);

        PageGap(12);
        PageWords("YourKeys", "YOUR KEYS", quiet: true);
        List<KeyValuePair<string, string>> own = _keys.Where(k => k.Value != KeyOff).OrderBy(k => k.Key, System.StringComparer.OrdinalIgnoreCase).ToList();
        if (own.Count == 0) PageWords("NoKeys", "None yet.", quiet: false, indent: 4);
        foreach ((string chord, string id) in own)
        {
            KeyItem? item = KeyItemOf(id);
            KeyRow(chord, item?.Name ?? "An item that is not there now (" + id + ")",
                ("Change…", "Give this item another key in place of " + chord, () => AskKeyFor(id), item != null),
                ("Remove", $"Take {chord} from this item" + (item is { BuiltIn.Length: > 0 } ? $"; its built-in key ({item.BuiltIn}) is not touched" : ""), () => TakeKey(chord), true));
        }

        PageGap(12);
        PageWords("BuiltInKeys", "BUILT-IN KEYS", quiet: true);
        PageWords("BuiltInWords", "The keys Bones starts with, for the menu lines that have one. Change gives the line another key and turns its built-in key off; Turn off frees the key; Turn on puts it back. Turning and zooming the view with the arrows, + and -, Q and E stay as they are.", quiet: true, above: 0);
        MenuFindEntries();
        foreach ((string id, MenuOption option) in _menuOptions.Where(o => BuiltInChord(o.Value.Key).Length > 0).OrderBy(o => o.Value.Name, System.StringComparer.OrdinalIgnoreCase).ToList())
        {
            string chord = BuiltInChord(option.Key);
            bool taken = _keys.TryGetValue(chord, out string? to);
            string state = !taken ? "" : to == KeyOff ? " · turned off" : " · given to " + (KeyItemOf(to!)?.Name ?? "another item");
            string own2 = KeyOf(id);
            KeyRow(chord + state + (own2.Length > 0 ? " · yours: " + own2 : ""), option.Name,
                ("Change…", $"Give this line a key of your own; its built-in key ({chord}) is then turned off", () => { if (!_keys.ContainsKey(chord)) _keys[chord] = KeyOff; AskKeyFor(id); KeysChanged(); }, true),
                (taken && to == KeyOff ? "Turn on" : "Turn off", taken && to == KeyOff ? $"Let {chord} do this again" : $"Stop {chord} doing this, without giving the key to anything else",
                    () => { if (taken && to == KeyOff) TakeKey(chord); else { _keys[chord] = KeyOff; KeysChanged(); } }, !taken || to == KeyOff));
        }
    }

    /// <summary>A line of the Keys page: the key, what it is for, and two small buttons.</summary>
    private void KeyRow(string chord, string name, params (string Text, string Tip, System.Action Do, bool Ready)[] buttons)
    {
        HBoxContainer row = new() { Name = "KeyRow" };
        row.AddThemeConstantOverride("separation", 10);
        Label key = new() { Name = "Key", Text = chord, CustomMinimumSize = new Vector2(Look.Px(190), 0f), VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(key, 14);
        Look.MakeStrong(key);
        row.AddChild(key);
        Label what = new() { Name = "What", Text = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        Look.FontSize(what, 14);
        row.AddChild(what);
        foreach ((string text, string tip, System.Action act, bool ready) in buttons)
        {
            Button button = new() { Name = text.TrimEnd('…'), Text = text, FocusMode = Control.FocusModeEnum.None, Disabled = !ready, TooltipText = Bones.Ui.Tips.Text(tip), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            Look.FontSize(button, 13);
            button.Pressed += act;
            row.AddChild(button);
        }
        PageLine(row, indent: 4, above: 6);
    }

    // ---- Kept with the preferences ------------------------------------------------------------

    private string KeysKept() => string.Join(";", _keys.OrderBy(k => k.Key, System.StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value));

    private void ReadKeys(string kept)
    {
        _keys.Clear();
        foreach (string part in kept.Split(';', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
        {
            int at = part.IndexOf('=');
            if (at > 0 && at < part.Length - 1) _keys[part[..at]] = part[(at + 1)..];
        }
    }
}
