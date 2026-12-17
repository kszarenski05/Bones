// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones.Model;

/// <summary>
/// The features as the right edge lists them (M12): one flat list in
/// Measurements and one in Points and notes, a row to each feature; the
/// chosen row unfolds in place with its figures, its note and its buttons.
/// While a feature is being placed, the placing box (under On now) carries
/// the hint and the buttons to finish, take back a point, cancel and turn the
/// magnifier on or off, and the new measurement's row stands first in the
/// list with its figure so far.
/// </summary>
public partial class ModelPanel
{
    private VBoxContainer _measuresRows = null!, _marksRows = null!;
    /// <summary>The row of the measurement being placed, first in Measurements while it is placed.</summary>
    private PanelContainer _draftRow = null!;
    private Label _marksEmpty = null!;
    /// <summary>Each feature's row, by its id; a row is kept while its feature is, so that a change does not rebuild the list.</summary>
    private readonly Dictionary<string, PanelContainer> _items = new();
    /// <summary>Where the chosen feature's part waits while nothing is chosen.</summary>
    private Control _editorPark = null!;
    private Label _noteLine = null!;
    private Button _goTo = null!, _renameButton = null!, _more = null!;
    private HFlowContainer _rowButtons = null!;
    /// <summary>The chosen feature's name, or its note, is open for typing.</summary>
    private bool _renaming, _noting;

    private Label _placingTitle = null!, _placingCount = null!;
    private HBoxContainer _placingHeading = null!;
    private Button _magnifierButton = null!;

    /// <summary>The box that says what is being placed, with its buttons (M12-placing); the right edge puts it under On now.</summary>
    public Control PlacingBox { get; private set; } = null!;
    /// <summary>Whether the magnifier is on while points are placed; set by the window, which draws it.</summary>
    public Func<bool>? MagnifierOn { get; set; }
    /// <summary>The magnifier is to be turned on or off (its button in the placing box).</summary>
    public event Action? MagnifierWanted;

    private const int RowFont = 15, SmallFont = 14;

    // ---- Building ----------------------------------------------------------------------

    private void BuildLists(VBoxContainer page)
    {
        _empty = NewLabel("");
        Bones.Ui.Look.FontSize(_empty, SmallFont);
        _empty.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        page.AddChild(_empty);
        _measuresRows = new VBoxContainer { Name = "MeasuresList", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _measuresRows.AddThemeConstantOverride("separation", 2);
        page.AddChild(_measuresRows);
        _draftRow = NewRow("");
        _draftRow.Name = "PlacingRow";
        _draftRow.Visible = false;
        _draftRow.TooltipText = Bones.Ui.Tips.Text("The measurement being placed, with its figure so far. It is added to the list when it is finished");
        _measuresRows.AddChild(_draftRow);
        _editorPark = new Control { Name = "ChosenFeaturePark", Visible = false };
        page.AddChild(_editorPark);

        VBoxContainer marksPage = new() { Name = "MarksPage", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        marksPage.AddThemeConstantOverride("separation", 6);
        MarksPage = marksPage;
        _marksEmpty = NewLabel("No points or notes yet. + adds one: a point, a line, a round area, a painted area or a note on the bone.");
        Bones.Ui.Look.FontSize(_marksEmpty, SmallFont);
        _marksEmpty.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        marksPage.AddChild(_marksEmpty);
        _marksRows = new VBoxContainer { Name = "MarksList", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _marksRows.AddThemeConstantOverride("separation", 2);
        marksPage.AddChild(_marksRows);
    }

    private void BuildPlacingBox()
    {
        MarginContainer outer = new() { Name = "PlacingBox", Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        outer.AddThemeConstantOverride("margin_left", 12);
        outer.AddThemeConstantOverride("margin_right", 12);
        outer.AddThemeConstantOverride("margin_top", 6);
        outer.AddThemeConstantOverride("margin_bottom", 6);
        PanelContainer box = new() { Name = "Box", MouseFilter = MouseFilterEnum.Stop };
        box.AddThemeStyleboxOverride("panel", Bones.Ui.Look.Box(Bones.Ui.Look.Chosen, 6, 10, Bones.Ui.Look.Accent, 1));
        outer.AddChild(box);
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 8);
        box.AddChild(column);

        _placingHeading = new HBoxContainer { Name = "Heading", MouseFilter = MouseFilterEnum.Ignore };
        _placingHeading.AddThemeConstantOverride("separation", 8);
        column.AddChild(_placingHeading);
        _placingTitle = new Label { Name = "Title", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Bones.Ui.Look.FontSize(_placingTitle, RowFont);
        Bones.Ui.Look.MakeStrong(_placingTitle);
        _placingTitle.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
        _placingHeading.AddChild(_placingTitle);
        _placingCount = new Label { Name = "Count" };
        Bones.Ui.Look.FontSize(_placingCount, 13);
        _placingCount.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        _placingHeading.AddChild(_placingCount);

        _prompt = NewLabel("");
        Bones.Ui.Look.FontSize(_prompt, SmallFont);
        _prompt.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
        column.AddChild(_prompt);

        // Two to a row, each with the key that does the same.
        _pickRow = new GridContainer { Name = "PlacingButtons", Columns = 2 };
        _pickRow.AddThemeConstantOverride("h_separation", 6);
        _pickRow.AddThemeConstantOverride("v_separation", 6);
        column.AddChild(_pickRow);
        _finishPick = KeyButton("Finish", "Enter", () => FinishPicking(), "Finish with the points picked so far (Enter, or double-click the last point)");
        _undoPick = KeyButton("Undo point", "Backspace", UndoPoint, "Take back the last point picked (Backspace)");
        _cancelPick = KeyButton("Cancel", "Esc", CancelPicking, "Stop without adding anything (Escape)");
        _magnifierButton = KeyButton("Magnifier", "M", () => MagnifierWanted?.Invoke(), "Turn the magnifier on or off: a close view of the spot under the pointer while points are placed (M)");
        _magnifierButton.ToggleMode = true;
        foreach (Button button in new[] { _finishPick, _undoPick, _cancelPick, _magnifierButton }) _pickRow.AddChild(button);

        _brushRow = new HBoxContainer { Name = "BrushButtons" };
        _brushRow.AddThemeConstantOverride("separation", 6);
        column.AddChild(_brushRow);
        _brushMode = NewButton("Painting", () => SetBrushErases(!BrushErases), "Switch between painting and unpainting. Dragging with the right mouse button, or holding Shift while dragging, also unpaints");
        _brushMode.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _brushRow.AddChild(_brushMode);
        Button smaller = NewButton("−", () => SetBrushRadius(BrushRadius / 1.25), "A smaller brush (Ctrl and the wheel down)");
        smaller.CustomMinimumSize = new Vector2(42f, 42f);
        _brushRow.AddChild(smaller);
        _brushSize = NewLabel("", wrap: false);
        _brushSize.TooltipText = Bones.Ui.Tips.Text("How far the brush reaches from the pointer, measured along the surface");
        _brushSize.MouseFilter = MouseFilterEnum.Stop;
        _brushRow.AddChild(_brushSize);
        Button larger = NewButton("+", () => SetBrushRadius(BrushRadius * 1.25), "A larger brush (Ctrl and the wheel up)");
        larger.CustomMinimumSize = new Vector2(42f, 42f);
        _brushRow.AddChild(larger);
        Button done = NewButton("Done", StopPainting, "Put the brush down. The paint is kept (Escape)");
        _brushRow.AddChild(done);
        foreach (Button button in _brushRow.GetChildren().OfType<Button>()) button.CustomMinimumSize = new Vector2(button.CustomMinimumSize.X, 38f);

        PlacingBox = outer;
    }

    /// <summary>A button with its words at the left and the key that does the same, quieter, at the right.</summary>
    private static Button KeyButton(string text, string key, Action pressed, string tip)
    {
        Button button = new()
        {
            Name = text.Replace(" ", ""),
            CustomMinimumSize = new Vector2(0f, 36f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text(tip),
        };
        button.Pressed += pressed;
        MarginContainer pad = new() { MouseFilter = MouseFilterEnum.Ignore };
        pad.SetAnchorsPreset(LayoutPreset.FullRect);
        pad.AddThemeConstantOverride("margin_left", 10);
        pad.AddThemeConstantOverride("margin_right", 10);
        button.AddChild(pad);
        HBoxContainer row = new() { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        pad.AddChild(row);
        Label words = new() { Text = text, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(words, RowFont);
        words.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
        row.AddChild(words);
        Label keyWords = new() { Text = key, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(keyWords, 13);
        keyWords.AddThemeColorOverride("font_color", Bones.Ui.Look.Dim);
        row.AddChild(keyWords);
        return button;
    }

    /// <summary>The chosen feature's part, moved into its row: its figures, its note, its name while it is renamed, and its buttons.</summary>
    private void BuildEditor()
    {
        _editor = new VBoxContainer { Name = "ChosenFeature", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _editor.AddThemeConstantOverride("separation", 6);
        _editorPark.AddChild(_editor);

        _name = new LineEdit { Name = "NameField", PlaceholderText = "Name of the feature", CustomMinimumSize = new Vector2(0f, 38f), TooltipText = Bones.Ui.Tips.Text("The feature's name, shown beside it on the model. Enter or Escape when done") };
        Bones.Ui.Look.FontSize(_name, RowFont);
        _name.TextChanged += Rename;
        _name.TextSubmitted += _ => StopTyping();
        // Losing the focus can come while the part is being moved to another row: the typing stops a moment later.
        _name.FocusExited += () => { if (_renaming) Callable.From(StopTyping).CallDeferred(); };
        _name.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                StopTyping();
                _name.AcceptEvent();
            }
        };
        _editor.AddChild(_name);

        _details = NewLabel("");
        Bones.Ui.Look.FontSize(_details, SmallFont);
        _details.AddThemeColorOverride("font_color", Bones.Ui.Look.Text);
        _editor.AddChild(_details);

        _noteLine = NewLabel("");
        _noteLine.Name = "NoteLine";
        Bones.Ui.Look.FontSize(_noteLine, SmallFont);
        _noteLine.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        _noteLine.MouseFilter = MouseFilterEnum.Stop;
        _noteLine.MouseDefaultCursorShape = CursorShape.PointingHand;
        _noteLine.TooltipText = Bones.Ui.Tips.Text("The feature's note. Click to write or change it");
        _noteLine.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                BeginNotes(_selectedId);
                _noteLine.AcceptEvent();
            }
        };
        _editor.AddChild(_noteLine);

        _note = new TextEdit
        {
            Name = "NoteField",
            PlaceholderText = "Note (optional)",
            CustomMinimumSize = new Vector2(0f, 76f),
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            TooltipText = Bones.Ui.Tips.Text("A note about the feature. It shows under its name in the list, and when the pointer rests on its name on the model. Click elsewhere when done"),
        };
        Bones.Ui.Look.FontSize(_note, SmallFont);
        _note.TextChanged += () => Annotate(_note.Text);
        _note.FocusExited += () => { if (_noting) Callable.From(StopTyping).CallDeferred(); };
        _editor.AddChild(_note);

        // They wrap onto a second line where the panel is narrow or the text large.
        _rowButtons = new HFlowContainer { Name = "ChosenButtons" };
        _rowButtons.AddThemeConstantOverride("h_separation", 6);
        _rowButtons.AddThemeConstantOverride("v_separation", 6);
        _editor.AddChild(_rowButtons);
        _goTo = SmallButton("Go to it", () => Select(_selectedId, focus: true), "Turn the model so that this feature faces you");
        _renameButton = SmallButton("Rename  F2", () => BeginEdit(_selectedId), "Change the feature's name (F2)");
        _placeAgain = SmallButton(MenuPlaceAgainText, PlaceOrPaintAgain, "Pick this feature's place on the model again. Its name, note, colour and the place of its name are kept");
        _more = SmallButton("⋯", () =>
        {
            if (_selectedId.Length > 0 && _more.IsInsideTree()) OpenMenu(_selectedId, _more.GlobalPosition + new Vector2(0f, _more.Size.Y));
        }, "Everything else for this feature: its colour, figures on the view, copying its figures, hiding and deleting it (as its right-click)");
        _more.CustomMinimumSize = new Vector2(36f, 32f);
        foreach (Button button in new[] { _goTo, _renameButton, _placeAgain, _more }) _rowButtons.AddChild(button);
    }

    private static Button SmallButton(string text, Action pressed, string tip)
    {
        Button button = new() { Text = text, CustomMinimumSize = new Vector2(0f, 32f), FocusMode = FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
        Bones.Ui.Look.FontSize(button, SmallFont);
        button.Pressed += pressed;
        return button;
    }

    /// <summary>A row of the list: a tick to show or hide, the feature's colour, its name and its figure; the chosen row unfolds under them.</summary>
    private PanelContainer NewRow(string id)
    {
        PanelContainer row = new() { Name = "FeatureRow", MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.SetMeta("feature", id);
        VBoxContainer column = new() { Name = "Column", MouseFilter = MouseFilterEnum.Pass };
        column.AddThemeConstantOverride("separation", 6);
        row.AddChild(column);
        HBoxContainer top = new() { Name = "Top", MouseFilter = MouseFilterEnum.Pass };
        top.AddThemeConstantOverride("separation", 8);
        column.AddChild(top);
        CheckBox tick = new() { Name = "Shown", FocusMode = FocusModeEnum.None, Visible = id.Length > 0, TooltipText = Bones.Ui.Tips.Text("Shown on the model. Untick to hide it") };
        tick.Toggled += shown =>
        {
            if (!_filling) SetShownFor(id, shown);
        };
        top.AddChild(tick);
        TextureRect dot = new()
        {
            Name = "Dot", StretchMode = TextureRect.StretchModeEnum.KeepCentered, CustomMinimumSize = new Vector2(18f, 0f), MouseFilter = MouseFilterEnum.Pass,
            TooltipText = Bones.Ui.Tips.Text("Its colour on the model. Double-click to change it"),
        };
        top.AddChild(dot);
        Label name = new() { Name = "Name", ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        Bones.Ui.Look.FontSize(name, RowFont);
        top.AddChild(name);
        Label value = new() { Name = "Value", MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        Bones.Ui.Look.FontSize(value, SmallFont);
        value.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        top.AddChild(value);
        row.GuiInput += e => RowInput(row, top, e);
        LookOfRow(row, chosen: false);
        return row;
    }

    private static void LookOfRow(PanelContainer row, bool chosen)
    {
        StyleBoxFlat box = Bones.Ui.Look.Box(chosen ? Bones.Ui.Look.Selected : new Color(0f, 0f, 0f, 0f), 4, -1, chosen ? Bones.Ui.Look.FieldLine : null, chosen ? 1 : 0);
        box.ContentMarginLeft = 6;
        box.ContentMarginRight = 8;
        box.ContentMarginTop = 5;
        box.ContentMarginBottom = chosen ? 8 : 5;
        row.AddThemeStyleboxOverride("panel", box);
        if (row.GetNodeOrNull<Label>("Column/Top/Name") is { } name)
        {
            if (chosen) Bones.Ui.Look.MakeStrong(name);
            else name.RemoveThemeFontOverride("font");
        }
    }

    private void RowInput(PanelContainer row, Control top, InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true } press) return;
        string id = row.GetMeta("feature").AsString();
        if (id.Length == 0) return;
        bool onTop = top.GetGlobalRect().HasPoint(row.GetGlobalRect().Position + press.Position);
        // A covered name: a click shows it, and chooses nothing.
        if (_covered?.Contains(id) == true && press.ButtonIndex == MouseButton.Left)
        {
            UncoverWanted?.Invoke(id);
            row.AcceptEvent();
            return;
        }
        switch (press.ButtonIndex)
        {
            // A double-click on the colour changes the colour; anywhere else on the row, the name.
            case MouseButton.Left when press.DoubleClick && Row(id) is { Editable: true }
                && row.GetNodeOrNull<Control>("Column/Top/Dot") is { } dot && dot.GetGlobalRect().Grow(4f).HasPoint(row.GetGlobalRect().Position + press.Position):
                if (id != _selectedId) Select(id);
                ColourWanted?.Invoke(id, row.GetGlobalRect().Position + press.Position + new Vector2(0f, 12f));
                break;
            case MouseButton.Left when press.DoubleClick:
                BeginEdit(id);
                break;
            // A click on the chosen row's own line folds it; on any other row, chooses it and turns the model to it.
            case MouseButton.Left when id == _selectedId && onTop:
                Select("");
                break;
            case MouseButton.Left when id != _selectedId:
                Select(id, focus: true);
                break;
            case MouseButton.Right:
                OpenMenu(id, row.GetGlobalRect().Position + press.Position);
                break;
            default:
                return;
        }
        row.AcceptEvent();
    }

    // ---- Filling ----------------------------------------------------------------------

    /// <summary>
    /// Bring both lists up to the scan's features: rows are kept for the
    /// features that are still there and only their words change, so that
    /// typing in the chosen one's name or note is not disturbed.
    /// </summary>
    private void FillList()
    {
        _rows.Clear();
        _filling = true;
        if (_model != null)
        {
            foreach (Annotation annotation in _model.Product.Annotations) _rows.Add((annotation, _model.Authoring));
            if (!_model.Authoring)
                foreach (Annotation annotation in _model.Own.Annotations) _rows.Add((annotation, true));
        }
        HashSet<string> present = _rows.Select(r => r.Annotation.Id).ToHashSet();
        foreach (string gone in _items.Keys.Where(k => !present.Contains(k)).ToList())
        {
            PanelContainer old = _items[gone];
            if (_editor.GetParent() is { } home && old.IsAncestorOf(home)) ParkEditor();
            old.GetParent()?.RemoveChild(old);
            old.QueueFree();
            _items.Remove(gone);
        }
        int measures = 1, marks = 0;
        foreach ((Annotation annotation, bool editable) in _rows)
        {
            bool mark = IsMark(annotation.Kind);
            VBoxContainer list = mark ? _marksRows : _measuresRows;
            if (!_items.TryGetValue(annotation.Id, out PanelContainer? row))
            {
                row = NewRow(annotation.Id);
                _items[annotation.Id] = row;
            }
            if (row.GetParent() != list)
            {
                row.GetParent()?.RemoveChild(row);
                list.AddChild(row);
            }
            list.MoveChild(row, mark ? marks++ : measures++);
            FillRow(row, annotation, editable);
        }
        _filling = false;
        MarksCount = _rows.Count(r => IsMark(r.Annotation.Kind));
        MeasuresCount = _rows.Count - MarksCount;
        PlaceEditor();
        PagesChanged?.Invoke();
    }

    private void FillRow(PanelContainer row, Annotation annotation, bool editable)
    {
        string name = annotation.Name.Trim().Length > 0 ? annotation.Name.Trim() : "(no name yet)";
        string value = annotation.Kind == AnnotationKind.Section ? SectionValue?.Invoke(annotation) ?? "" : AnnotationLayer.ValueOf(annotation, Surface?.Invoke());
        CheckBox tick = row.GetNode<CheckBox>("Column/Top/Shown");
        tick.SetPressedNoSignal(annotation.Shown);
        tick.TooltipText = Bones.Ui.Tips.Text(annotation.Shown ? "Shown on the model. Untick to hide it" : "Hidden. Tick to show it on the model");
        row.GetNode<TextureRect>("Column/Top/Dot").Texture = Swatch(AnnotationLayer.ColourOf(annotation), false, 12);
        Label nameLabel = row.GetNode<Label>("Column/Top/Name");
        nameLabel.Text = name;
        nameLabel.AddThemeColorOverride("font_color", annotation.Shown ? Bones.Ui.Look.Text : Bones.Ui.Look.Dim);
        Label valueLabel = row.GetNode<Label>("Column/Top/Value");
        valueLabel.Text = value + (!_model!.Authoring && editable ? "  · yours" : "");
        valueLabel.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        if (_covered?.Contains(annotation.Id) == true)
        {
            // Its name is covered here as on the bone (Cover the names).
            nameLabel.Text = "Covered";
            nameLabel.AddThemeColorOverride("font_color", Bones.Ui.Look.Dim);
            valueLabel.Text = "show";
            valueLabel.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
            row.TooltipText = Bones.Ui.Tips.Text("Its name is covered. Click to show it");
            return;
        }
        string note = annotation.Note.Trim();
        row.TooltipText = Bones.Ui.Tips.Text($"{name}: {KindWord(annotation.Kind)}{(value.Length > 0 ? ", " + value : "")}."
            + (note.Length > 0 ? "\n" + note : "") + "\nClick to choose it and turn the model to it; double-click to rename it; right-click for everything else.");
    }

    /// <summary>Put the chosen feature's part into its row, or away when nothing is chosen.</summary>
    private bool _placingEditor;

    private void PlaceEditor()
    {
        if (_editor == null || _placingEditor) return;
        _placingEditor = true;
        try
        {
            PlaceEditorNow();
        }
        finally
        {
            _placingEditor = false;
        }
    }

    private void PlaceEditorNow()
    {
        if (_items.TryGetValue(_selectedId, out PanelContainer? row) && row.GetNode<VBoxContainer>("Column") is { } column)
        {
            if (_editor.GetParent() != column)
            {
                _editor.GetParent()?.RemoveChild(_editor);
                column.AddChild(_editor);
            }
        }
        else ParkEditor();
        foreach ((string id, PanelContainer each) in _items) LookOfRow(each, id == _selectedId);
    }

    private void ParkEditor()
    {
        if (_editor.GetParent() == _editorPark) return;
        _editor.GetParent()?.RemoveChild(_editor);
        _editorPark.AddChild(_editor);
    }

    /// <summary>For tests: which list the chosen feature's part is in, "measures" or "marks"; "" when nothing is chosen.</summary>
    public string EditorHome =>
        _items.TryGetValue(_selectedId, out PanelContainer? row) && _editor.GetParent() == row.GetNodeOrNull("Column")
            ? (row.GetParent() == _marksRows ? "marks" : "measures") : "";

    /// <summary>For tests: the rows of a list as they stand, "measures" or "marks": (feature id, name, figure, chosen, unfolded).</summary>
    public List<(string Id, string Name, string Value, bool Chosen, bool Unfolded)> ListRows(string which) =>
        (which == "marks" ? _marksRows : _measuresRows).GetChildren().OfType<PanelContainer>().Where(r => r.Visible)
            .Select(r => (r.GetMeta("feature").AsString(), r.GetNode<Label>("Column/Top/Name").Text, r.GetNode<Label>("Column/Top/Value").Text,
                r.GetMeta("feature").AsString() is { Length: > 0 } id && id == _selectedId, r.GetNode("Column").IsAncestorOf(_editor) && _editor.Visible))
            .ToList();

    /// <summary>For tests: a feature's row in the list, to click on.</summary>
    public Control? RowOf(string id) => id.Length == 0 ? _draftRow : _items.GetValueOrDefault(id);

    /// <summary>For tests: the chosen row's buttons by their words, and whether its name or note is open for typing.</summary>
    public IReadOnlyList<string> ChosenButtons => _rowButtons.GetChildren().OfType<Button>().Where(b => b.Visible).Select(b => b.Text).ToList();
    public bool Renaming => _renaming && _name.IsVisibleInTree();
    public bool WritingNote => _noting && _note.IsVisibleInTree();
    public string NoteLine => _noteLine.Visible ? _noteLine.Text : "";

    // ---- Refreshing -------------------------------------------------------------------

    private void RefreshEmpty(bool has)
    {
        bool placingMeasure = _picking is { } kind && !IsMark(kind);
        _empty.Text = !has ? "Choose a scan from the list to see and mark its features."
            : "No measurements yet. + adds one: a distance, an angle, a fitted shape, a height or an area, each saying what to click.";
        _empty.Visible = (!has || MeasuresCount == 0) && !placingMeasure && _showExplanations;
        _marksEmpty.Visible = has && MarksCount == 0 && _showExplanations;
    }

    /// <summary>Bring the placing box up to date (the magnifier was turned on or off elsewhere).</summary>
    public void RefreshPlacingBox()
    {
        if (_prompt != null) RefreshPlacing();
    }

    private void RefreshPlacing()
    {
        bool placing = _picking != null || IsPainting;
        PlacingBox.Visible = placing || _prompt.Visible;
        _placingTitle.Text = PlacingTitle();
        _placingCount.Text = PlacingCount();
        _placingHeading.Visible = _placingTitle.Text.Length > 0;
        _magnifierButton.Visible = _picking != null;
        _magnifierButton.SetPressedNoSignal(MagnifierOn?.Invoke() ?? true);
        foreach (Button button in new[] { _finishPick, _undoPick, _cancelPick, _magnifierButton })
            button.Modulate = button.Disabled ? new Color(1f, 1f, 1f, 0.45f) : Colors.White;

        // The measurement being placed stands first in its list, with its figure so far.
        bool drafting = _picking is { } kind && !IsMark(kind) && !IsPlacingAgain;
        _draftRow.Visible = drafting;
        if (drafting)
        {
            string word = KindWord(_picking!.Value);
            _draftRow.GetNode<Label>("Column/Top/Name").Text = char.ToUpperInvariant(word[0]) + word[1..] + "   placing…";
            _draftRow.GetNode<Label>("Column/Top/Value").Text = Draft is { } draft ? AnnotationLayer.ValueOf(draft, Surface?.Invoke()) : "";
            _draftRow.GetNode<TextureRect>("Column/Top/Dot").Texture = Swatch(Bones.Ui.Look.Accent, false, 12);
            LookOfRow(_draftRow, chosen: true);
        }
    }

    /// <summary>What is being placed and which point comes next, for the model's menu's heading: "Placing a distance · point 2 of 2".</summary>
    public string PlacingHeading => string.Join(" · ", new[] { PlacingTitle(), PlacingCount() }.Where(s => s.Length > 0));

    /// <summary>What the placing box's heading says: what is being placed.</summary>
    private string PlacingTitle()
    {
        if (IsPainting) return "Painting";
        if (_picking is not { } kind)
            return _boardWanted.Length > 0 || _boardTask != null ? "Placing a board" : _fitPaintWanted != null ? "Fitting a shape to paint" : "";
        if (IsPlacingAgain && Row(_replacingId) is { } again) return $"Placing {Named(again.Annotation)} again";
        string what = kind switch
        {
            AnnotationKind.Point => "a point",
            AnnotationKind.Line => "a line",
            AnnotationKind.Area => "a round area",
            AnnotationKind.Distance => "a distance",
            AnnotationKind.Polygon => "an area",
            AnnotationKind.Angle => "an angle",
            AnnotationKind.Board => "a board",
            AnnotationKind.Fit => "a " + FitMeasure.Title(_fitShape).ToLowerInvariant(),
            AnnotationKind.Height => "a height",
            _ => "a feature",
        };
        return "Placing " + what;
    }

    /// <summary>Which point comes next, and of how many when the kind has a set number (or a least number, while fewer are picked).</summary>
    private string PlacingCount()
    {
        if (_picking is not { } kind || _waitingForSurface != null) return "";
        int next = kind is AnnotationKind.Line or AnnotationKind.Area ? (_firstPick == null ? 1 : 2) : _points.Count + 1;
        int of = kind switch
        {
            AnnotationKind.Point => 1,
            AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Board => 2,
            AnnotationKind.Angle => _angleLines ? 4 : 3,
            AnnotationKind.Height => HeightPoints,
            AnnotationKind.Distance => 2,
            AnnotationKind.Polygon => 3,
            AnnotationKind.Fit => FitMeasure.Fewest(_fitShape),
            _ => 0,
        };
        string word = kind == AnnotationKind.Fit ? "spot" : "point";
        return of > 0 && next <= of ? $"{word} {next} of {of}" : $"{word} {next}";
    }

    /// <summary>The chosen feature's part: its figures, note, name field while renaming, and buttons.</summary>
    private void RefreshChosen()
    {
        (Annotation Annotation, bool Editable)? selected = Selected();
        _editor.Visible = selected != null;
        if (selected is { } row)
        {
            _filling = true;
            if (_name.Text != row.Annotation.Name) _name.Text = row.Annotation.Name;
            if (_note.Text != row.Annotation.Note) _note.Text = row.Annotation.Note;
            _name.Editable = row.Editable;
            _note.Editable = row.Editable;
            _name.Visible = _renaming && row.Editable;
            _note.Visible = _noting && row.Editable;
            string note = row.Annotation.Note.Trim();
            _noteLine.Text = note.Length > 0 ? "✎ " + note : "✎ Add a note";
            _noteLine.Visible = !_note.Visible && (note.Length > 0 || row.Editable);
            _noteLine.MouseFilter = row.Editable ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
            _renameButton.Visible = row.Editable && !_name.Visible;
            bool paint = row.Editable && row.Annotation.Kind == AnnotationKind.Brush;
            _placeAgain.Text = paint ? "Paint more" : "Place again";
            _placeAgain.TooltipText = Bones.Ui.Tips.Text(paint ? "Pick the brush up again to add to this painted area or trim it"
                : "Pick this feature's place on the model again. Its name, note, colour and the place of its name are kept");
            _placeAgain.Visible = paint ? _paintingId != row.Annotation.Id : CanPlaceAgain(row);
            _placeAgain.Disabled = _picking != null || IsPainting;
            // Surface areas take a moment to work out, so they are worked out once per feature, not on every keystroke.
            if (_detailsFor.Id != row.Annotation.Id || row.Annotation.Id == _paintingId)
                _detailsFor = (row.Annotation.Id, DetailsOf(row.Annotation));
            _details.Text = _detailsFor.Text;
            _details.Visible = _detailsFor.Text.Length > 0;
            _filling = false;
        }
        PlaceEditor();
    }

    // ---- Typing a name or a note ------------------------------------------------------------

    /// <summary>Choose a feature and open its note for typing.</summary>
    public void BeginNotes(string id)
    {
        if (Row(id) is not { } row) return;
        PageWanted?.Invoke(IsMark(row.Annotation.Kind) ? PageMarks : PageMeasures);
        if (id != _selectedId) Select(id);
        if (!row.Editable) return;
        _noting = true;
        _renaming = false;
        Refresh();
        if (IsInsideTree() && _note.IsVisibleInTree()) _note.GrabFocus();
    }

    private void StopTyping()
    {
        if (!_renaming && !_noting) return;
        _renaming = _noting = false;
        _history.EndRun();
        Refresh();
    }

    private void PlaceOrPaintAgain()
    {
        if (Selected() is not { } row) return;
        if (row.Annotation.Kind == AnnotationKind.Brush) ResumePainting(_selectedId);
        else PlaceAgain(_selectedId);
    }

    /// <summary>
    /// The chosen feature's keys, when no box has the keys and the pointer's
    /// focus is not elsewhere in the window: F2 renames it, Delete deletes it
    /// and Ctrl+C copies its figures. Returns true when the key was one of them.
    /// </summary>
    private bool ChosenFeatureKey(InputEventKey key)
    {
        if (Selected() is not { } row || IsPicking || IsPainting) return false;
        if (GetViewport()?.GuiGetFocusOwner() is { } owner && !IsAncestorOf(owner)) return false;
        switch (key.Keycode)
        {
            case Key.F2 when !key.IsCommandOrControlPressed() && row.Editable:
                BeginEdit(_selectedId);
                return true;
            case Key.Delete when !key.IsCommandOrControlPressed() && row.Editable:
                DeleteSelected();
                return true;
            case Key.C when key.IsCommandOrControlPressed() && !key.ShiftPressed:
                CopyWanted?.Invoke(row.Annotation);
                return true;
        }
        return false;
    }
}
