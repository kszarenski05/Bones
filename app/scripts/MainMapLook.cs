// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Globalization;
using System.Linq;
using Bones.Core;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// The colour map's look (the rework plan's R-30): a small window, opened
/// only from the key's own right-click menu, for the range the colours run
/// across (typed in the unit on show, or set from the scan), how strongly
/// the colours show, how much of the bone shows through, and colours of
/// the person's own. Everything changes the map and its key at once and is
/// kept with the layout, one look for each kind of map. Where these
/// controls finally sit is for the colour-map mock-up (M10).
/// </summary>
public partial class Main
{
    private Window? _mapRangeWindow;
    private Label _mapRangeTitle = null!, _mapLowName = null!, _mapHighName = null!, _mapRangeSaid = null!, _mapOwnName = null!;
    private LineEdit _mapLowEdit = null!, _mapHighEdit = null!;
    private Button _mapRangeUse = null!, _mapRangeFromScan = null!, _mapRangeClose = null!;
    private HSlider _mapStrength = null!, _mapTint = null!;
    private ColorPickerButton _mapOwnLow = null!, _mapOwnMiddle = null!, _mapOwnHigh = null!;
    private bool _fillingMapRange;

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private void BuildMapRangeWindow()
    {
        // A window of its own, as the rulers' options are: it stays while a colour is chosen and while the model is turned.
        _mapRangeWindow = new Window
        {
            Name = "ColourMapRange",
            Title = "Colour map: range, strength and colours",
            Visible = false,
            Transient = true,
            Exclusive = false,
            Unresizable = true,
            WrapControls = true,
        };
        _mapRangeWindow.CloseRequested += () => _mapRangeWindow.Hide();
        _mapRangeWindow.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _mapRangeWindow.Hide();
        };
        AddChild(_mapRangeWindow);
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _mapRangeWindow.AddChild(backing);
        MarginContainer margin = new();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) margin.AddThemeConstantOverride(side, 14);
        _mapRangeWindow.AddChild(margin);
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);

        _mapRangeTitle = new Label { Text = "" };
        Bones.Ui.Look.FontSize(_mapRangeTitle, 17);
        column.AddChild(_mapRangeTitle);

        GridContainer grid = new() { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(grid);

        LineEdit Field(out Label name)
        {
            name = new Label { CustomMinimumSize = new Vector2(300f, 0f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
            grid.AddChild(name);
            LineEdit edit = new() { CustomMinimumSize = new Vector2(120f, 34f), SelectAllOnFocus = true };
            edit.TextSubmitted += _ => UseTypedRange();
            grid.AddChild(edit);
            return edit;
        }
        _mapLowEdit = Field(out _mapLowName);
        _mapHighEdit = Field(out _mapHighName);

        HBoxContainer rangeButtons = new();
        rangeButtons.AddThemeConstantOverride("separation", 8);
        column.AddChild(rangeButtons);
        _mapRangeUse = new Button { Text = "Use this range", CustomMinimumSize = new Vector2(150f, 34f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Draw the map from the two ends typed above, for every scan, until the range is set from the scan again. Enter in either box does the same") };
        _mapRangeUse.Pressed += UseTypedRange;
        rangeButtons.AddChild(_mapRangeUse);
        _mapRangeFromScan = new Button { Text = "Set from the scan", CustomMinimumSize = new Vector2(150f, 34f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Let each scan's own values set the range again, as the app starts: the colours are full at what 95 in a hundred of its points do not pass") };
        _mapRangeFromScan.Pressed += () =>
        {
            if (_colourMap == ColourMap.None) return;
            MapLook look = LookOf(_colourMap);
            look.Low = look.High = 0;
            _mapRangeSaid.Text = "The range is set from each scan.";
            MapLookChanged();
        };
        rangeButtons.AddChild(_mapRangeFromScan);

        _mapRangeSaid = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(434f, 0f) };
        _mapRangeSaid.AddThemeColorOverride("font_color", Bones.Ui.Look.Hint);
        column.AddChild(_mapRangeSaid);

        GridContainer looks = new() { Columns = 2 };
        looks.AddThemeConstantOverride("h_separation", 14);
        looks.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(looks);
        HSlider Slider(string label, string tip, double least, double most, double step, System.Action<double> changed)
        {
            looks.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(150f, 0f) });
            HSlider slider = new() { MinValue = least, MaxValue = most, Step = step, CustomMinimumSize = new Vector2(270f, 30f), FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
            slider.ValueChanged += value => { if (!_fillingMapRange) changed(value); };
            looks.AddChild(slider);
            return slider;
        }
        // The strength runs from a quarter to four times on a doubling scale, so that the middle of the slider is "as the values run".
        _mapStrength = Slider("Strength of colour", "How quickly the colours reach full colour: to the right, slight curves (or thin places) already show strongly; to the left, only the strongest do. In the middle, the colours run evenly with the values",
            -2, 2, 0.25, value => { if (_colourMap != ColourMap.None) { LookOf(_colourMap).Strength = System.Math.Pow(2, value); MapLookChanged(); } });
        _mapTint = Slider("Bone showing through", "How much of the bone shows through the colours: to the left, mostly the bone, lightly tinted; to the right, the map's colours alone, as the app starts",
            MapLook.LeastTint, 1, 0.05, value => { if (_colourMap != ColourMap.None) { LookOf(_colourMap).Tint = value; MapLookChanged(); } });

        _mapOwnName = new Label { Text = "Your own colours", CustomMinimumSize = new Vector2(150f, 0f) };
        looks.AddChild(_mapOwnName);
        HBoxContainer own = new();
        own.AddThemeConstantOverride("separation", 6);
        looks.AddChild(own);
        ColorPickerButton Pick(int which)
        {
            ColorPickerButton pick = new() { CustomMinimumSize = new Vector2(84f, 32f), EditAlpha = false, FocusMode = Control.FocusModeEnum.None };
            pick.ColorChanged += colour => { if (!_fillingMapRange) SetOwnMapColour(which, colour); };
            pick.PopupClosed += SaveLayout;
            own.AddChild(pick);
            return pick;
        }
        _mapOwnLow = Pick(0);
        _mapOwnMiddle = Pick(1);
        _mapOwnHigh = Pick(2);

        HBoxContainer foot = new() { Alignment = BoxContainer.AlignmentMode.End };
        column.AddChild(foot);
        _mapRangeClose = new Button { Text = "Close", CustomMinimumSize = new Vector2(110f, 34f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Close this window. Everything chosen here is already in use and kept") };
        _mapRangeClose.Pressed += () => _mapRangeWindow.Hide();
        foot.AddChild(_mapRangeClose);
    }

    /// <summary>Make the window show the look of the map on show, in the unit on show.</summary>
    private void FillMapRangeWindow()
    {
        if (_mapRangeWindow == null || _colourMap == ColourMap.None) return;
        _fillingMapRange = true;
        bool thickness = _colourMap == ColourMap.Thickness;
        MapLook look = LookOf(_colourMap);
        string unit = Measure.NameOf(Measure.Unit);
        double perUnit = Measure.MillimetresPer(Measure.Unit);
        _mapRangeTitle.Text = thickness ? "Thickness map" : "Curvature map";
        _mapLowName.Text = thickness ? $"Palest at this thickness or less ({unit})" : $"Hollows (concave) in full colour at a radius of ({unit}) or less";
        _mapHighName.Text = thickness ? $"Darkest at this thickness or more ({unit})" : $"Bulges (convex) in full colour at a radius of ({unit}) or less";
        _mapLowEdit.TooltipText = Bones.Ui.Tips.Text(thickness
            ? $"The thickness drawn in the palest colour, and anything thinner, in {unit}. 0 for the thinnest. Press Enter to use it"
            : $"How sharply a hollow must be curved to be drawn in full colour: the radius of a ball as curved, in {unit}. Smaller radii are sharper curves. Press Enter to use it");
        _mapHighEdit.TooltipText = Bones.Ui.Tips.Text(thickness
            ? $"The thickness drawn in the darkest colour, and anything thicker, in {unit}. Press Enter to use it"
            : $"How sharply a bulge must be curved to be drawn in full colour: the radius of a ball as curved, in {unit}. Press Enter to use it");

        // The ends now in use: typed, or the scan's own.
        (double low, double high) shown = (0, 0);
        if (look.RangeTyped) shown = thickness ? (look.Low, look.High) : (look.Low > 0 ? look.Low : look.High, look.High);
        else if (_mapDrawn is { } map && map.Kind == _colourMap)
        {
            double range = System.Math.Max(map.Range, 1e-12) * Measure.ModelScale;
            shown = thickness ? (0, range) : (1 / range, 1 / range);
        }
        _mapLowEdit.Text = shown.high > 0 ? Number(shown.low / perUnit) : "";
        _mapHighEdit.Text = shown.high > 0 ? Number(shown.high / perUnit) : "";
        _mapRangeFromScan.Disabled = !look.RangeTyped;
        _mapStrength.Value = System.Math.Log2(look.Strength);
        _mapTint.Value = look.Tint;

        string[] colours = look.Colours(thickness);
        if (look.Reverse) System.Array.Reverse(colours);
        string[] own = look.HasOwn(thickness) ? new[] { look.OwnLow, look.OwnMiddle.Length > 0 ? look.OwnMiddle : colours[1], look.OwnHigh } : colours;
        _mapOwnLow.Color = Color.FromHtml(own[0]);
        _mapOwnMiddle.Color = Color.FromHtml(own[1]);
        _mapOwnHigh.Color = Color.FromHtml(own[2]);
        _mapOwnMiddle.Visible = !thickness;
        _mapOwnLow.TooltipText = Bones.Ui.Tips.Text(thickness ? "Your own colour for thin places. Choosing one uses your own colours" : "Your own colour for hollows (concave). Choosing one uses your own colours");
        _mapOwnMiddle.TooltipText = Bones.Ui.Tips.Text("Your own colour for flat places. Choosing one uses your own colours");
        _mapOwnHigh.TooltipText = Bones.Ui.Tips.Text(thickness ? "Your own colour for thick places. Choosing one uses your own colours" : "Your own colour for bulges (convex). Choosing one uses your own colours");
        _mapOwnName.Text = look.Set == MapLook.Own ? "Your own colours (in use)" : "Your own colours";
        _fillingMapRange = false;
    }

    /// <summary>Open the window for the map on show, beside the key, wholly inside the app's window.</summary>
    private void OpenMapRangeWindow()
    {
        if (_colourMap == ColourMap.None) return;
        if (_mapRangeWindow == null) BuildMapRangeWindow();
        _mapRangeSaid.Text = "";
        FillMapRangeWindow();
        if (!IsInsideTree()) return;
        if (_mapRangeWindow!.Visible)
        {
            _mapRangeWindow.GrabFocus();
            return;
        }
        _mapRangeWindow.ResetSize();
        // First to the middle of the app's window, then by a step measured inside it to the right of the key.
        _mapRangeWindow.PopupCentered();
        Vector2 room = GetViewport().GetVisibleRect().Size, size = _mapRangeWindow.Size;
        Vector2 wanted = _mapLegend.IsVisibleInTree() ? _mapLegend.GlobalPosition + new Vector2(_mapLegend.Size.X + 16f, 0f) : _viewArea.GlobalPosition + new Vector2(16f, 76f);
        wanted = new Vector2(Mathf.Clamp(wanted.X, 8f, Mathf.Max(8f, room.X - size.X - 8f)), Mathf.Clamp(wanted.Y, 40f, Mathf.Max(40f, room.Y - size.Y - 8f)));
        Vector2 middle = (room - size) * 0.5f;
        _mapRangeWindow.Position += new Vector2I(Mathf.RoundToInt(wanted.X - middle.X), Mathf.RoundToInt(wanted.Y - middle.Y));
    }

    /// <summary>Use the two ends typed: checked first, then kept in millimetres whatever the unit on show.</summary>
    private void UseTypedRange()
    {
        if (_colourMap == ColourMap.None) return;
        bool thickness = _colourMap == ColourMap.Thickness;
        double perUnit = Measure.MillimetresPer(Measure.Unit);
        double low = MapLook.ReadLength(_mapLowEdit.Text, perUnit), high = MapLook.ReadLength(_mapHighEdit.Text, perUnit);
        string problem = MapLook.CheckRange(thickness, low, high);
        if (problem.Length > 0)
        {
            _mapRangeSaid.Text = problem;
            return;
        }
        MapLook look = LookOf(_colourMap);
        look.Low = low;
        look.High = high;
        _mapRangeSaid.Text = "In use for every scan, until it is set from the scan again.";
        MapLookChanged();
    }

    /// <summary>A colour of the person's own for one end or the middle of the map on show; the map takes their own colours.</summary>
    private void SetOwnMapColour(int which, Color colour)
    {
        if (_colourMap == ColourMap.None) return;
        bool thickness = _colourMap == ColourMap.Thickness;
        MapLook look = LookOf(_colourMap);
        string[] now = new[] { _mapOwnLow.Color, _mapOwnMiddle.Color, _mapOwnHigh.Color }.Select(c => "#" + c.ToHtml(false)).ToArray();
        now[which] = "#" + colour.ToHtml(false);
        look.OwnLow = now[0];
        look.OwnMiddle = thickness ? "" : now[1];
        look.OwnHigh = now[2];
        // The pickers show the colours in the order they are chosen in, so Reverse is set aside once colours of one's own are chosen.
        look.Reverse = false;
        look.Set = MapLook.Own;
        _mapLegendKey = "";
        // While a colour window is open the layout is written when it closes; the map and key follow at once.
        RefreshDisplayMenus();
        if (!(which == 0 ? _mapOwnLow : which == 1 ? _mapOwnMiddle : _mapOwnHigh).GetPopup().Visible) SaveLayout();
        _mapOwnName.Text = "Your own colours (in use)";
    }

    // ---- Kept with the layout ---------------------------------------------------------

    private void LoadMapLooks(ConfigFile file)
    {
        _curvatureLook = MapLook.FromText(file.GetValue("display", "map_look_curvature", "").AsString(), thickness: false);
        _thicknessLook = MapLook.FromText(file.GetValue("display", "map_look_thickness", "").AsString(), thickness: true);
    }

    private void SaveMapLooks(ConfigFile file)
    {
        file.SetValue("display", "map_look_curvature", _curvatureLook.ToText());
        file.SetValue("display", "map_look_thickness", _thicknessLook.ToText());
    }

    /// <summary>"Put the display back": each map's look as the app starts. Colours of the person's own are kept for next time.</summary>
    private void PutMapLooksBack()
    {
        _curvatureLook.PutBack();
        _thicknessLook.PutBack();
        _mapLegendKey = "";
        _mapRangeWindow?.Hide();
    }
}
