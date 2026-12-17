// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Choosing a colour (2026-12-10): a double-click on a feature's
/// colour in the lists of the right edge opens a small chooser at the
/// pointer, with the colours of Preferences › Colours and "Other…"; "Other…",
/// here and in every menu that offers colours, opens the colour palette for
/// any colour at all. Preferences › Colours keeps the list itself.
/// </summary>
public partial class Main
{
    private PopupPanel? _colourChooser;
    private GridContainer _colourChooserGrid = null!;
    private Label _colourChooserTitle = null!;
    private string _colourChooserFor = "";
    private ConfirmationDialog? _colourWindow;
    private ColorPicker _colourWindowPicker = null!;
    private System.Action<string>? _colourWindowPicked;

    private void WireColours()
    {
        ColourList.AskOther = OpenColourWindow;
        _modelPanel.ColourWanted += OpenColourChooser;
    }

    /// <summary>The small chooser for a feature's colour, at a spot in the window: the list's colours, and Other….</summary>
    private void OpenColourChooser(string featureId, Vector2 at)
    {
        if (_modelPanel.FeatureById(featureId) is not { } feature) return;
        if (_colourChooser == null)
        {
            _colourChooser = new PopupPanel { Name = "ColourChooser" };
            VBoxContainer box = new();
            box.AddThemeConstantOverride("separation", 8);
            _colourChooser.AddChild(box);
            _colourChooserTitle = new Label { Name = "Title" };
            Look.FontSize(_colourChooserTitle, 13);
            _colourChooserTitle.AddThemeColorOverride("font_color", Look.Quiet);
            box.AddChild(_colourChooserTitle);
            _colourChooserGrid = new GridContainer { Name = "Colours", Columns = 8 };
            _colourChooserGrid.AddThemeConstantOverride("h_separation", 4);
            _colourChooserGrid.AddThemeConstantOverride("v_separation", 4);
            box.AddChild(_colourChooserGrid);
            Button other = new()
            {
                Name = "Other", Text = "Other…", FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text("Open the colour palette to choose any colour at all for this feature"),
            };
            Look.FontSize(other, 14);
            other.Pressed += () =>
            {
                string id = _colourChooserFor;
                _colourChooser.Hide();
                if (_modelPanel.FeatureById(id) is { } chosen)
                    OpenColourWindow(AnnotationLayer.ColourOf(chosen), hex => _modelPanel.RecolourFor(id, hex));
            };
            box.AddChild(other);
            AddChild(_colourChooser);
        }
        _colourChooserFor = featureId;
        _colourChooserTitle.Text = "Colour of " + (feature.Name.Trim().Length > 0 ? feature.Name.Trim() : "this feature");
        foreach (Node old in _colourChooserGrid.GetChildren())
        {
            _colourChooserGrid.RemoveChild(old);
            old.QueueFree();
        }
        Color now = AnnotationLayer.ColourOf(feature);
        foreach ((string name, string hex) in ColourList.List)
        {
            Color colour = new(hex);
            bool on = now.IsEqualApprox(colour);
            Button swatch = new()
            {
                Name = "Swatch", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(Look.Px(26), Look.Px(26)),
                TooltipText = Bones.Ui.Tips.Text(name + (on ? " (its colour now)" : "")),
            };
            swatch.SetMeta("hex", hex);
            foreach (string state in new[] { "normal", "hover", "pressed", "focus" })
                swatch.AddThemeStyleboxOverride(state, Look.Box(colour, 4, 0, on || state == "hover" ? Look.Text : Look.FieldLine, on ? 2 : 1));
            swatch.Pressed += () =>
            {
                _modelPanel.RecolourFor(_colourChooserFor, hex);
                _colourChooser.Hide();
            };
            _colourChooserGrid.AddChild(swatch);
        }
        _colourChooser.ResetSize();
        _colourChooser.Popup(new Rect2I(Mathf.RoundToInt(at.X), Mathf.RoundToInt(at.Y), 0, 0));
    }

    /// <summary>The colour palette, for any colour at all: it starts on a colour, holds the list's colours as its ready ones, and gives the colour chosen as "#rrggbb" on OK.</summary>
    private void OpenColourWindow(Color start, System.Action<string> picked)
    {
        if (_colourWindow == null)
        {
            _colourWindow = new ConfirmationDialog { Name = "ColourWindow", Title = "Choose a colour", OkButtonText = "Use this colour", Unresizable = false };
            _colourWindowPicker = new ColorPicker { Name = "Picker", EditAlpha = false, PresetsVisible = true, CanAddSwatches = false };
            _colourWindow.AddChild(_colourWindowPicker);
            _colourWindow.GetOkButton().TooltipText = Bones.Ui.Tips.Text("Use the colour on show");
            _colourWindow.GetCancelButton().TooltipText = Bones.Ui.Tips.Text("Close the palette and change nothing");
            _colourWindow.Confirmed += () => _colourWindowPicked?.Invoke(ColourList.Hex(_colourWindowPicker.Color));
            AddChild(_colourWindow);
        }
        _colourWindowPicked = picked;
        foreach (Color old in _colourWindowPicker.GetPresets()) _colourWindowPicker.ErasePreset(old);
        foreach ((_, string hex) in ColourList.List) _colourWindowPicker.AddPreset(new Color(hex));
        _colourWindowPicker.Color = new Color(start.R, start.G, start.B);
        _colourWindow.ResetSize();
        _colourWindow.PopupCentered();
    }

    // ---- Preferences › Colours ----------------------------------------------------------------

    private void ColoursPage()
    {
        PageHeading("Colours", isNew: true);
        PageWords("ColoursWords", "The colours offered wherever a colour is chosen for a point, a line, an area, a painted area or a bookmark. Change one, give it a name, take one away or add your own; \"Other…\" beside them always opens the whole palette.", quiet: true, above: 0);
        PageGap(8);
        VBoxContainer rows = new() { Name = "ColourRows" };
        rows.AddThemeConstantOverride("separation", 6);
        List<(string Name, string Hex)> list = ColourList.List.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            int at = i;
            HBoxContainer row = new() { Name = "Colour" + i };
            row.AddThemeConstantOverride("separation", 8);
            ColorPickerButton pick = new()
            {
                Name = "Pick", Color = new Color(list[i].Hex), EditAlpha = false, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(Look.Px(64), 32f),
                TooltipText = Bones.Ui.Tips.Text("This colour of the list. Click to change it in the palette"),
            };
            pick.PopupClosed += () => ChangeListColour(at, hex: ColourList.Hex(pick.Color));
            row.AddChild(pick);
            LineEdit name = new()
            {
                Name = "Name", Text = list[i].Name, CustomMinimumSize = new Vector2(Look.Px(200), 32f), MaxLength = 24,
                TooltipText = Bones.Ui.Tips.Text("The colour's name, as menus and tooltips give it. Enter when done"),
            };
            Look.FontSize(name, 14);
            name.TextSubmitted += text => ChangeListColour(at, name: text);
            name.FocusExited += () => ChangeListColour(at, name: name.Text);
            row.AddChild(name);
            Button up = new() { Name = "Up", Text = "↑", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f), Disabled = i == 0, TooltipText = Bones.Ui.Tips.Text("Move this colour one place earlier in the list") };
            up.Pressed += () => MoveListColour(at, -1);
            row.AddChild(up);
            Button down = new() { Name = "Down", Text = "↓", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f), Disabled = i == list.Count - 1, TooltipText = Bones.Ui.Tips.Text("Move this colour one place later in the list") };
            down.Pressed += () => MoveListColour(at, 1);
            row.AddChild(down);
            Button remove = new() { Name = "Remove", Text = "×", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(30f, 30f), Disabled = list.Count <= 1, TooltipText = Bones.Ui.Tips.Text("Take this colour off the list. Features and bookmarks already in it keep their colour") };
            remove.Pressed += () =>
            {
                List<(string, string)> now = ColourList.List.ToList();
                if (at >= now.Count || now.Count <= 1) return;
                now.RemoveAt(at);
                SetColourList(now);
            };
            row.AddChild(remove);
            rows.AddChild(row);
        }
        PageLine(rows);
        PageGap(8);
        Button add = new()
        {
            Name = "AddColour", Text = "+ Add a colour…", FocusMode = Control.FocusModeEnum.None, Disabled = list.Count >= ColourList.Most, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = Bones.Ui.Tips.Text(list.Count >= ColourList.Most ? $"The list holds at most {ColourList.Most} colours: take one away first" : "Choose a colour in the palette and put it at the end of the list"),
        };
        Look.FontSize(add, 14);
        add.Pressed += () => OpenColourWindow(new Color("#9aa7b4"), hex => SetColourList(ColourList.List.Append((ColourList.NameFor(hex), hex))));
        PageLine(add);
    }

    private void ChangeListColour(int at, string? hex = null, string? name = null)
    {
        List<(string Name, string Hex)> now = ColourList.List.ToList();
        if (at >= now.Count) return;
        (string Name, string Hex) was = now[at];
        (string Name, string Hex) next = (name?.Trim() ?? was.Name, hex ?? was.Hex);
        // A colour whose name was only its own number takes the new colour's.
        if (hex != null && was.Name == ColourList.NameFor(was.Hex)) next.Name = ColourList.NameFor(hex);
        if (next.Name.Length == 0) next.Name = ColourList.NameFor(next.Hex);
        if (next == was) return;
        now[at] = next;
        SetColourList(now);
    }

    private void MoveListColour(int at, int by)
    {
        List<(string, string)> now = ColourList.List.ToList();
        if (at < 0 || at >= now.Count || at + by < 0 || at + by >= now.Count) return;
        (now[at], now[at + by]) = (now[at + by], now[at]);
        SetColourList(now);
    }

    /// <summary>Take a new list of colours, keep it with the preferences, and show Preferences' page again if it is the one on show.</summary>
    private void SetColourList(IEnumerable<(string Name, string Hex)> colours)
    {
        ColourList.Set(colours.ToList());
        if (!_layoutLoading) SaveLayout();
        if (_prefsWindow is { Visible: true } && _prefsPart == PreferencePart.Colours)
            Callable.From(() => { if (_prefsWindow is { Visible: true } && _prefsPart == PreferencePart.Colours) ShowPreferencePart(PreferencePart.Colours); }).CallDeferred();
    }
}
