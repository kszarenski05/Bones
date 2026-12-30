// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The table of measurements (M12-table): every feature of the scan on show
/// in one table, its main figure and the rest beside it, each point's
/// position; narrowed to one kind or grouped by kind, sorted by a column,
/// with the columns chosen; the chosen row's figures, buttons and note under
/// it; copied as text for a spreadsheet, or saved as a CSV file in
/// millimetres and degrees. It widens the right edge (the Skeleton folding to
/// its rail, the view staying beside it so that a chosen row shows on the
/// bone), or opens as a window of its own. A double-click on a row goes to
/// the feature.
/// </summary>
public partial class Main
{
    private Window? _tableWindow;
    /// <summary>The table and everything with it: in the right edge, or in the window.</summary>
    private VBoxContainer _tableBox = null!;
    /// <summary>Where the table sits in the right edge, in place of its parts.</summary>
    private MarginContainer _tablePanelHome = null!;
    private MarginContainer _tableWindowHome = null!;
    private Label _tableScan = null!;
    private Button _tableToWindow = null!, _tableToPanel = null!, _tableGroupButton = null!;
    private Bones.Ui.ChoiceRow _tableKinds = null!;
    private HBoxContainer _tableScaleRow = null!;
    private Tree _tableTree = null!;
    private VBoxContainer _tableChosen = null!;
    private Label _tableChosenTitle = null!, _tableChosenFigures = null!, _tableChosenNote = null!;
    private LineEdit _tableName = null!;
    private TextEdit _tableNoteField = null!;
    private Button _tableRename = null!, _tablePlaceAgain = null!, _tableDelete = null!;
    private Label _tableNote = null!;
    private FileDialog? _tableDialog;
    /// <summary>The feature each row stands for, in the order shown.</summary>
    private readonly List<string> _tableRows = new();
    /// <summary>What the table was last filled for, so that it is filled again when that changes.</summary>
    private string _tableFilledFor = "";
    /// <summary>The feature chosen in the table.</summary>
    private string _tableChosenId = "";
    /// <summary>True while the table is in the right edge in place of its parts.</summary>
    private bool _tableInPanel;
    /// <summary>The table opens as a window, not in the right edge (the last way it was shown; kept with the layout).</summary>
    private bool _tableAsWindow;
    private float _rightWidthBeforeTable = DefaultRightWidth;
    /// <summary>How far the bone was slid along the screen to sit in the middle of the view beside the table, to slide it back; and whether that is still to do (once the window is laid out).</summary>
    private float _tableShift;
    private bool _tableShiftDue;
    /// <summary>The frame from which the window is laid out anew after the table widened the right edge.</summary>
    private ulong _tableShiftFrame;
    private bool _leftOpenBeforeTable;
    /// <summary>Which kinds the table shows: 0 all, then one of MeasurementTable.Groups.</summary>
    private int _tableKind;
    private bool _tableGrouped;
    /// <summary>The column the rows are sorted by (-1: the features list's order), and whether downward.</summary>
    private int _tableSortColumn = -1;
    private bool _tableSortDown;
    /// <summary>The columns left out (by their place in TableColumns); the name is always shown.</summary>
    private readonly HashSet<int> _tableColumnsOff = new();

    /// <summary>The words of the menus' line that opens it.</summary>
    private const string TableText = "Table of measurements…";
    private const string TableTitle = "Table of measurements";
    /// <summary>The table's columns: (title, width, what it holds).</summary>
    private static readonly (string Title, int Width, string Tip)[] TableColumns =
    {
        ("Name", 200, "The feature's name"),
        ("Kind", 190, "What kind of feature or measurement it is"),
        ("Figure", 120, "Its main figure"),
        ("More figures", 300, "Its other figures, or a point's position"),
        ("✎", 36, "A note, when the feature has one: rest the pointer on ✎ to read it"),
    };
    /// <summary>The widest the right edge grows for the table (M12-table), less where the window is narrower.</summary>
    private const float TableWidthWanted = 900f;

    private void BuildMeasurementTable()
    {
        _tableBox = new VBoxContainer { Name = "MeasurementTableBox", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _tableBox.AddThemeConstantOverride("separation", 8);

        // The scan, and where the table is shown.
        HBoxContainer top = new() { Name = "TableTop" };
        top.AddThemeConstantOverride("separation", 10);
        _tableBox.AddChild(top);
        _tableScan = new Label { ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center };
        Bones.Ui.Look.FontSize(_tableScan, 14);
        _tableScan.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        top.AddChild(_tableScan);
        _tableToWindow = TableButton("⧉ Open as a window", "Take the table out of the right edge into a window of its own, which can be moved and sized", () => ShowTable(asWindow: true));
        top.AddChild(_tableToWindow);
        _tableToPanel = TableButton("⤡ Back to the panel", "Close the table and put the right edge back as it was: its parts, its width, and the Skeleton panel if it was open", CloseTable);
        _tableToPanel.Name = "TableBack";
        top.AddChild(_tableToPanel);

        // Which kinds, then what can be done with them.
        _tableKinds = new Bones.Ui.ChoiceRow { Name = "TableKinds" };
        _tableKinds.Make(new[] { ("All", "Every feature and measurement of the scan") }
            .Concat(MeasurementTable.Groups.Select(g => (g, g switch
            {
                "Lengths" => "Distances, lines on the surface, boards and heights",
                "Angles" => "Angles at a corner and between two lines",
                "Fitted shapes" => "Spheres, circles, planes and cylinders fitted to the bone",
                "Areas" => "Polygons, round and painted areas, and kept slices",
                _ => "Points marked on the bone, with their positions",
            }))).ToList(), 0);
        _tableKinds.Chosen += kind =>
        {
            _tableKind = kind;
            FillMeasurementTable();
        };
        _tableBox.AddChild(_tableKinds);

        // The row wraps where the window leaves the right edge narrow.
        HFlowContainer actions = new() { Name = "TableActions" };
        actions.AddThemeConstantOverride("h_separation", 8);
        actions.AddThemeConstantOverride("v_separation", 6);
        _tableBox.AddChild(actions);
        actions.AddChild(TableButton("+ Add a measurement", "The Measure menu: each kind of measurement, saying what you click", () =>
        {
            if (_tableWindow is { Visible: true }) _tableWindow.Hide();
            OpenRightMenu(MenuMeasure);
        }));
        _tableGroupButton = TableButton("Group by kind", "Put the rows together by kind (lengths, angles, fitted shapes, areas, points), each group under its heading", () =>
        {
            _tableGrouped = _tableGroupButton.ButtonPressed;
            SaveLayout();
            FillMeasurementTable();
        });
        _tableGroupButton.ToggleMode = true;
        actions.AddChild(_tableGroupButton);
        Button columns = TableButton("Columns…", "Choose which columns the table shows; the name is always shown", () => { });
        columns.Pressed += () => _bar.OpenAt(_columnsMenu, columns.GetGlobalRect().Position + new Vector2(0f, columns.Size.Y));
        actions.AddChild(columns);
        Button copy = TableButton("Copy every figure", "Put every figure on the clipboard, one to a row, in millimetres and degrees, ready to paste into a spreadsheet", () => CopyFigures());
        copy.Name = "TableCopy";
        actions.AddChild(copy);
        actions.AddChild(TableButton("Save as CSV…", "Save every figure, one to a row, as a CSV file in millimetres and degrees, with each point's position, for a spreadsheet or a statistics program", AskWhereToSaveTable));

        // A word on the scale, while it is not confirmed.
        _tableScaleRow = new HBoxContainer { Name = "TableScale" };
        _tableScaleRow.AddThemeConstantOverride("separation", 10);
        _tableBox.AddChild(_tableScaleRow);
        Label scale = new()
        {
            Text = "The scale is not confirmed: lengths and areas marked ? may be wrong. Angles are not affected.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        Bones.Ui.Look.FontSize(scale, 14);
        scale.AddThemeColorOverride("font_color", Bones.Ui.Look.Warning);
        _tableScaleRow.AddChild(scale);
        _tableScaleRow.AddChild(TableButton("Confirm the scale…", "Say what unit the scan was made in, or measure a known length on it, so that its sizes can be trusted", () =>
        {
            if (ScanOnShow != null) OpenScaleWindow();
        }));

        _tableTree = new Tree
        {
            Name = "MeasurementRows",
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(0f, 220f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Click a row to see its figures below; double-click it to go to the feature on the bone; click a column's title to sort by it"),
        };
        Bones.Ui.Look.FontSize(_tableTree, 15);
        _tableTree.ItemSelected += () =>
        {
            if (_tableTree.GetSelected() is { } item && item.GetMetadata(0).AsString() is { Length: > 0 } id) TableRowPicked(id);
        };
        _tableTree.ItemActivated += () =>
        {
            if (_tableTree.GetSelected() is { } item && item.GetMetadata(0).AsString() is { Length: > 0 } id) TableRowChosen(_tableRows.IndexOf(id));
        };
        _tableTree.ColumnTitleClicked += (column, _) => SortTableBy(ShownColumns()[(int)column]);
        _tableBox.AddChild(_tableTree);

        BuildTableChosen();

        _tableNote = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200f, 0f) };
        Bones.Ui.Look.FontSize(_tableNote, 13);
        _tableNote.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        _tableBox.AddChild(_tableNote);

        // In the right edge: in place of its parts, inside the panel.
        _tablePanelHome = new MarginContainer { Name = "TableInPanel", Visible = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        foreach (string side in new[] { "margin_left", "margin_right", "margin_bottom" }) _tablePanelHome.AddThemeConstantOverride(side, 12);
        _tablePanelHome.AddThemeConstantOverride("margin_top", 8);
        _modelPanel.AddChild(_tablePanelHome);
        _tablePanelHome.AddChild(_tableBox);

        // Or as a window of its own.
        _tableWindow = new Window
        {
            Name = "MeasurementTable",
            Title = TableTitle,
            Visible = false,
            Transient = true,
            Exclusive = false,
            Unresizable = false,
            WrapControls = true,
            MinSize = new Vector2I(720, 360),
        };
        _tableWindow.CloseRequested += () => _tableWindow.Hide();
        _tableWindow.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _tableWindow.Hide();
        };
        AddChild(_tableWindow);
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _tableWindow.AddChild(backing);
        _tableWindowHome = new MarginContainer();
        _tableWindowHome.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) _tableWindowHome.AddThemeConstantOverride(side, 14);
        _tableWindow.AddChild(_tableWindowHome);

        _modelPanel.Changed += () =>
        {
            if (TableShown) PollMeasurementTable();
        };
        SetTableColumns();
    }

    /// <summary>Under the table: the chosen row's name and kind, its buttons, its figures and its note.</summary>
    private void BuildTableChosen()
    {
        _tableChosen = new VBoxContainer { Name = "TableChosen", Visible = false };
        _tableChosen.AddThemeConstantOverride("separation", 6);
        _tableBox.AddChild(_tableChosen);
        _tableChosenTitle = new Label { ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, VerticalAlignment = VerticalAlignment.Center };
        Bones.Ui.Look.FontSize(_tableChosenTitle, 15);
        Bones.Ui.Look.MakeStrong(_tableChosenTitle);
        _tableChosen.AddChild(_tableChosenTitle);
        HFlowContainer heading = new() { Name = "TableChosenButtons" };
        heading.AddThemeConstantOverride("h_separation", 8);
        heading.AddThemeConstantOverride("v_separation", 6);
        _tableChosen.AddChild(heading);
        heading.AddChild(TableButton("Go to it", "Turn the model so that this feature faces you", () => TableRowChosen(_tableRows.IndexOf(_tableChosenId))));
        _tableRename = TableButton("Rename  F2", "Change the feature's name", () =>
        {
            _tableName.Visible = true;
            _tableName.GrabFocus();
            _tableName.SelectAll();
        });
        heading.AddChild(_tableRename);
        _tablePlaceAgain = TableButton("Place again", "Pick this feature's place on the model again; the table gives way to the right edge's parts while you do", () =>
        {
            string id = _tableChosenId;
            CloseTable();
            _modelPanel.PlaceAgain(id);
        });
        heading.AddChild(_tablePlaceAgain);
        heading.AddChild(TableButton("Copy its figures", "Put this feature's figures on the clipboard, one to a row, in millimetres and degrees", () =>
        {
            if (TableChosenFeature() is { } feature) CopyFigures(new[] { feature });
        }));
        _tableDelete = TableButton("Delete", "Delete the feature (Ctrl+Z takes it back)", () =>
        {
            if (_tableChosenId.Length == 0) return;
            _modelPanel.Select(_tableChosenId);
            _modelPanel.DeleteSelected();
            _tableChosenId = "";
            FillMeasurementTable();
        });
        heading.AddChild(_tableDelete);

        _tableName = new LineEdit { Name = "TableName", Visible = false, CustomMinimumSize = new Vector2(0f, 36f), TooltipText = Bones.Ui.Tips.Text("The feature's name. Enter when done") };
        Bones.Ui.Look.FontSize(_tableName, 15);
        _tableName.TextChanged += text =>
        {
            if (_tableChosenId.Length == 0) return;
            if (_modelPanel.SelectedId != _tableChosenId) _modelPanel.Select(_tableChosenId);
            _modelPanel.Rename(text);
        };
        _tableName.TextSubmitted += _ => _tableName.Visible = false;
        _tableChosen.AddChild(_tableName);

        _tableChosenFigures = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200f, 0f) };
        Bones.Ui.Look.FontSize(_tableChosenFigures, 14);
        _tableChosen.AddChild(_tableChosenFigures);
        _tableChosenNote = new Label { Text = "Notes", MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_tableChosenNote, 13);
        _tableChosenNote.AddThemeColorOverride("font_color", Bones.Ui.Look.Dim);
        _tableChosen.AddChild(_tableChosenNote);
        _tableNoteField = new TextEdit
        {
            Name = "TableNoteField",
            PlaceholderText = "A note about this feature (optional)",
            CustomMinimumSize = new Vector2(0f, 64f),
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            TooltipText = Bones.Ui.Tips.Text("The feature's note: it shows under its name in the list, and when the pointer rests on its name on the model"),
        };
        Bones.Ui.Look.FontSize(_tableNoteField, 14);
        _tableNoteField.TextChanged += () =>
        {
            if (_tableChosenId.Length == 0 || !_tableNoteField.Editable) return;
            if (_modelPanel.SelectedId != _tableChosenId) _modelPanel.Select(_tableChosenId);
            _modelPanel.Annotate(_tableNoteField.Text);
        };
        _tableChosen.AddChild(_tableNoteField);
    }

    private static Button TableButton(string text, string tip, System.Action pressed)
    {
        Button button = new() { Text = text, CustomMinimumSize = new Vector2(0f, 32f), FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
        Bones.Ui.Look.FontSize(button, 14);
        button.Pressed += pressed;
        return button;
    }

    // ---- Where it is shown ------------------------------------------------------------

    /// <summary>True while the table is shown, in the right edge or as a window.</summary>
    private bool TableShown => _tableInPanel || _tableWindow is { Visible: true };

    /// <summary>Open the table for the scan on show, where it was last shown: widening the right edge (at first), or as a window.</summary>
    private void OpenMeasurementTable()
    {
        if (_specimenOnShow == null) return;
        ShowTable(_tableAsWindow);
    }

    private void ShowTable(bool asWindow)
    {
        if (_specimenOnShow == null) return;
        if (_tableWindow == null) BuildMeasurementTable();
        // Areas, paint, kept sections and fits to paint take their figures from the scan's surface.
        if (_surface == null) EnsureSurface();
        if (_tableAsWindow != asWindow)
        {
            _tableAsWindow = asWindow;
            SaveLayout();
        }
        if (asWindow)
        {
            if (_tableInPanel) PutRightEdgeBack();
            MoveTableBox(_tableWindowHome);
            FillMeasurementTable();
            if (!IsInsideTree()) return;
            if (_tableWindow!.Visible)
            {
                _tableWindow.GrabFocus();
                return;
            }
            // As large as the app's window allows, leaving room for the window's title and a margin.
            Vector2 room = GetViewport().GetVisibleRect().Size;
            _tableWindow.Size = new Vector2I((int)Mathf.Min(1000f, room.X - 40f), (int)Mathf.Clamp(room.Y - 120f, 360f, 760f));
            _tableWindow.PopupCentered(_tableWindow.Size);
            return;
        }
        if (_tableWindow!.Visible) _tableWindow.Hide();
        MoveTableBox(_tablePanelHome);
        if (!_tableInPanel)
        {
            _rightWidthBeforeTable = _rightDock.Width;
            // The Skeleton (or Bookmarks) panel folds to its rail, so that the view stays beside the table.
            _leftOpenBeforeTable = !_leftDock.Collapsed;
            if (_leftOpenBeforeTable) SetLeftShown(_leftPage, false);
            // The bone is drawn in the middle of the window: once the window is laid out anew, it slides into the middle of the view beside the table.
            _tableShiftDue = true;
            _tableShiftFrame = Engine.GetProcessFrames() + 2;
        }
        _tableInPanel = true;
        _modelPanel.Parts.GetParent<Control>().Visible = false;
        _tablePanelHome.Visible = true;
        _rightDock.Collapsed = false;
        _rightDock.Title = TableTitle;
        _rightDock.Width = TableWidth();
        FillMeasurementTable();
        WindowChanged();
    }

    /// <summary>How wide the right edge grows for the table: as M12-table draws it, less where the window leaves the view too little room.</summary>
    private float TableWidth()
    {
        float window = IsInsideTree() ? GetViewport().GetVisibleRect().Size.X : 1600f;
        float rail = _leftDock.Collapsed ? _leftDock.Size.X : 60f;
        return Mathf.Max(DefaultRightWidth, Mathf.Min(TableWidthWanted, window - rail - 480f));
    }

    /// <summary>Close the table, wherever it is: the right edge comes back as it was (⤡), or the window closes.</summary>
    private void CloseTable()
    {
        if (_tableWindow is { Visible: true }) _tableWindow.Hide();
        if (_tableInPanel) PutRightEdgeBack();
    }

    /// <summary>The right edge's parts, width and title as they were before the table widened it, and the left panel open again if it was.</summary>
    private void PutRightEdgeBack()
    {
        if (!_tableInPanel) return;
        _tableInPanel = false;
        // The bone slides back, unless it was centred again meanwhile (F).
        if (_tableShift != 0f && !_rig.IsCentred) _rig.PanBy(new Vector2(-_tableShift, 0f));
        _tableShift = 0f;
        _tableShiftDue = false;
        _tablePanelHome.Visible = false;
        _modelPanel.Parts.GetParent<Control>().Visible = true;
        _rightDock.Title = "View and measurements";
        _rightDock.Width = _rightWidthBeforeTable;
        if (_leftOpenBeforeTable && _leftDock.Collapsed) SetLeftShown(_leftPage, true);
        _leftOpenBeforeTable = false;
        WindowChanged();
    }

    private void MoveTableBox(Control home)
    {
        if (_tableBox.GetParent() == home) return;
        _tableBox.GetParent()?.RemoveChild(_tableBox);
        home.AddChild(_tableBox);
        _tableToWindow.Visible = home == _tablePanelHome;
        _tableToPanel.Text = home == _tablePanelHome ? "⤡ Back to the panel" : "⤡ Into the right edge";
        _tableToPanel.TooltipText = Bones.Ui.Tips.Text(home == _tablePanelHome
            ? "Close the table and put the right edge back as it was: its parts, its width, and the Skeleton panel if it was open"
            : "Close this window and show the table in the right edge instead, beside the view");
    }

    /// <summary>Each frame: fill the table again when the scan, the unit, the scale, the surface or a feature changes; give way to the parts while a feature is placed.</summary>
    private void PollMeasurementTable()
    {
        if (!TableShown) return;
        if (_tableInPanel && (_modelPanel.IsPicking || _modelPanel.IsPainting || _specimenOnShow == null))
        {
            PutRightEdgeBack();
            return;
        }
        if (_tableInPanel && _tableShiftDue && _viewArea.IsInsideTree() && Engine.GetProcessFrames() >= _tableShiftFrame)
        {
            _tableShiftDue = false;
            float shift = _viewArea.GetGlobalRect().GetCenter().X - GetViewport().GetVisibleRect().Size.X * 0.5f;
            if (Mathf.Abs(shift) > 4f && _subject != null)
            {
                _rig.PanBy(new Vector2(shift, 0f));
                _tableShift = shift;
            }
        }
        if (TableKey() != _tableFilledFor) FillMeasurementTable();
    }

    private string TableKey() =>
        $"{_specimenOnShow?.Id}|{_surface != null}|{Measure.Unit}|{Measure.ModelScale}|{Measure.ScaleUnconfirmed}|{AboutDirectionsWord()}|"
        + string.Join(";", _modelPanel.AllAnnotations().Select(a => $"{a.Id},{a.Name},{a.Note.Length},{a.Shown},{a.Colour},{a.Path.Count},{a.Painted.Count}"));

    /// <summary>The features the table lists, in the order of the features list.</summary>
    private List<Annotation> TableFeatures() => _modelPanel.AllAnnotations().ToList();

    private Annotation? TableChosenFeature() => _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == _tableChosenId);

    // ---- Columns, sorting, grouping ---------------------------------------------------------

    /// <summary>The columns shown, by their place in TableColumns.</summary>
    private List<int> ShownColumns() => Enumerable.Range(0, TableColumns.Length).Where(c => c == 0 || !_tableColumnsOff.Contains(c)).ToList();

    private void SetTableColumns()
    {
        List<int> shown = ShownColumns();
        _tableTree.Columns = shown.Count;
        for (int i = 0; i < shown.Count; i++)
        {
            int c = shown[i];
            string arrow = _tableSortColumn == c ? (_tableSortDown ? "  ▾" : "  ▴") : "";
            _tableTree.SetColumnTitle(i, TableColumns[c].Title + arrow);
            _tableTree.SetColumnTitleTooltipText(i, Bones.Ui.Tips.Text(TableColumns[c].Tip + ". Click to sort by it; again to sort the other way"));
            _tableTree.SetColumnTitleAlignment(i, HorizontalAlignment.Left);
            _tableTree.SetColumnCustomMinimumWidth(i, TableColumns[c].Width);
            _tableTree.SetColumnExpand(i, c is 0 or 3);
            _tableTree.SetColumnClipContent(i, true);
        }
    }

    /// <summary>The Columns… menu: a tick for each column but the name.</summary>
    private List<BarLine> TableColumnLines()
    {
        List<BarLine> lines = new() { BarLine.Heading("Columns") };
        for (int c = 1; c < TableColumns.Length; c++)
        {
            BarLine line = BarLine.Tick(BarTableColumn + c, c == 4 ? "Notes" : TableColumns[c].Title, !_tableColumnsOff.Contains(c), "Show or leave out this column: " + TableColumns[c].Tip.ToLowerInvariant());
            line.KeepsOpen = true;
            lines.Add(line);
        }
        return lines;
    }

    private void TableColumnChosen(int column)
    {
        if (column <= 0 || column >= TableColumns.Length) return;
        if (!_tableColumnsOff.Remove(column)) _tableColumnsOff.Add(column);
        if (_tableColumnsOff.Contains(_tableSortColumn)) _tableSortColumn = -1;
        SaveLayout();
        if (_tableWindow == null) return;
        SetTableColumns();
        FillMeasurementTable();
    }

    /// <summary>Sort by a column, upward; again by the same, downward; a third time, back to the features list's order.</summary>
    private void SortTableBy(int column)
    {
        if (_tableSortColumn != column) (_tableSortColumn, _tableSortDown) = (column, false);
        else if (!_tableSortDown) _tableSortDown = true;
        else _tableSortColumn = -1;
        SetTableColumns();
        FillMeasurementTable();
    }

    /// <summary>A figure in the app's unit, as the model and the list show it.</summary>
    private static string ShowFigure(MeasurementTable.Figure figure) => figure.Unit switch
    {
        MeasurementTable.Length => Measure.Show(figure.Value),
        MeasurementTable.Area => Measure.ShowArea(figure.Value),
        MeasurementTable.Angle => Measure.ShowAngle(figure.Value),
        MeasurementTable.Percent => figure.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " %",
        _ => ((int)System.Math.Round(figure.Value)).ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
    };

    private List<MeasurementTable.Figure> FiguresFor(Annotation feature) =>
        MeasurementTable.FiguresOf(feature, MarkSurface, a => _annotationLayer.OutlineOf(a, _surface), a => AnnotationLayer.FitOf(a, MarkSurface));

    /// <summary>One row's words, by column, and its main figure's value for sorting.</summary>
    private (string[] Cells, double Value, string Tip) TableCells(Annotation feature, ModelOrientation? orientation)
    {
        string name = feature.Name.Trim().Length > 0 ? feature.Name.Trim() : "(no name yet)";
        string[] cells = new string[TableColumns.Length];
        cells[0] = feature.Shown ? name : name + "  (hidden)";
        cells[1] = MeasurementTable.KindOf(feature);
        double value = double.MaxValue;
        string tip;
        if (feature.Kind == AnnotationKind.Point)
        {
            double[] at = MeasurementTable.InFrame(feature.Start, orientation);
            cells[2] = "position";
            cells[3] = orientation == null
                ? $"x {Measure.Show(at[0])}, y {Measure.Show(at[1])}, z {Measure.Show(at[2])} (the scan's own axes)"
                : $"right {Measure.Show(at[0])}, anterior {Measure.Show(at[1])}, superior {Measure.Show(at[2])}";
            tip = cells[3];
        }
        else
        {
            List<MeasurementTable.Figure> figures = FiguresFor(feature);
            bool needsSurface = _surface == null && (feature.Kind is AnnotationKind.Area or AnnotationKind.Brush or AnnotationKind.Section || FitMeasure.FromPaint(feature));
            cells[2] = figures.Count > 0 ? ShowFigure(figures[0]) : needsSurface ? "…" : "–";
            if (figures.Count > 0) value = figures[0].Value;
            cells[3] = figures.Count > 1 ? string.Join("; ", figures.Skip(1).Select(f => $"{f.What} {ShowFigure(f)}"))
                : figures.Count == 1 ? figures[0].What : needsSurface ? "comes once the scan's surface is prepared" : "";
            tip = string.Join("\n", figures.Select(f => $"{f.What}: {ShowFigure(f)}"));
        }
        cells[4] = feature.Note.Trim().Length > 0 ? "✎" : "";
        return (cells, value, tip);
    }

    private void FillMeasurementTable()
    {
        if (_tableWindow == null) return;
        _tableFilledFor = TableKey();
        _tableTree.Clear();
        _tableRows.Clear();
        TreeItem root = _tableTree.CreateItem();
        ModelOrientation? orientation = _modelPanel.Model?.Views.Orientation;
        List<Annotation> all = TableFeatures();
        string group = _tableKind > 0 && _tableKind <= MeasurementTable.Groups.Length ? MeasurementTable.Groups[_tableKind - 1] : "";
        List<(Annotation Feature, string[] Cells, double Value, string Tip)> rows = all
            .Where(f => group.Length == 0 || MeasurementTable.GroupOf(f.Kind) == group)
            .Select(f =>
            {
                (string[] cells, double value, string tip) = TableCells(f, orientation);
                return (Feature: f, Cells: cells, Value: value, Tip: tip);
            })
            .ToList();
        if (_tableSortColumn >= 0)
        {
            int c = _tableSortColumn;
            IOrderedEnumerable<(Annotation Feature, string[] Cells, double Value, string Tip)> sorted = c == 2
                ? (_tableSortDown ? rows.OrderByDescending(r => r.Value == double.MaxValue ? double.MinValue : r.Value) : rows.OrderBy(r => r.Value))
                : (_tableSortDown ? rows.OrderByDescending(r => r.Cells[c], System.StringComparer.CurrentCultureIgnoreCase) : rows.OrderBy(r => r.Cells[c], System.StringComparer.CurrentCultureIgnoreCase));
            rows = sorted.ToList();
        }
        List<int> shown = ShownColumns();
        IEnumerable<IGrouping<string, (Annotation Feature, string[] Cells, double Value, string Tip)>> groups = _tableGrouped
            ? rows.GroupBy(r => MeasurementTable.GroupOf(r.Feature.Kind)).OrderBy(g => System.Array.IndexOf(MeasurementTable.Groups, g.Key))
            : rows.GroupBy(_ => "");
        TreeItem? chosen = null;
        int measured = 0;
        foreach (var each in groups)
        {
            TreeItem parent = root;
            if (each.Key.Length > 0)
            {
                parent = _tableTree.CreateItem(root);
                parent.SetText(0, $"{each.Key.ToUpperInvariant()}   {each.Count()}");
                parent.SetCustomColor(0, Bones.Ui.Look.Dim);
                parent.SetSelectable(0, false);
                for (int i = 1; i < shown.Count; i++) parent.SetSelectable(i, false);
                parent.SetMetadata(0, "");
            }
            foreach ((Annotation feature, string[] cells, double value, string tip) in each)
            {
                TreeItem row = _tableTree.CreateItem(parent);
                for (int i = 0; i < shown.Count; i++)
                {
                    row.SetText(i, cells[shown[i]]);
                    if (!feature.Shown) row.SetCustomColor(i, Bones.Ui.Look.Dim);
                }
                int more = shown.IndexOf(3), note = shown.IndexOf(4);
                if (more >= 0) row.SetTooltipText(more, Bones.Ui.Tips.Text(tip.Length > 0 ? tip : cells[3]));
                if (note >= 0 && feature.Note.Trim().Length > 0) row.SetTooltipText(note, Bones.Ui.Tips.Text(feature.Note.Trim()));
                row.SetMetadata(0, feature.Id);
                if (value != double.MaxValue) measured++;
                if (feature.Id == _tableChosenId) chosen = row;
                _tableRows.Add(feature.Id);
            }
        }
        if (chosen != null)
        {
            chosen.Select(0);
            _tableTree.ScrollToItem(chosen);
        }
        else _tableChosenId = "";

        string scan = _specimenOnShow != null ? ScanListName(_specimenOnShow) : "";
        _tableWindow.Title = TableTitle + ": " + scan;
        _tableScan.Text = scan;
        _tableKinds.SetText(0, $"All {all.Count}");
        _tableKinds.On = _tableKind;
        _tableGroupButton.SetPressedNoSignal(_tableGrouped);
        _tableScaleRow.Visible = Measure.ScaleUnconfirmed;
        int count = _tableRows.Count;
        _tableNote.Text = (all.Count == 0 ? "No features marked on this scan yet. " : $"{count} of {all.Count} feature{(all.Count == 1 ? "" : "s")} shown, {measured} with figures. ")
            + $"Click a row for its figures below; double-click it to go to it on the bone. Figures in {(Measure.Unit == LengthUnit.Inches ? "inches" : "millimetres")} as the app shows them"
            + (Measure.ScaleUnconfirmed ? ", marked ? while the scan's scale is not confirmed" : "")
            + ". Positions are " + (orientation == null ? "along the scan's own axes, until its views are set up." : "toward the body's right, front and top, from the scan's own origin.")
            + " A copy or a CSV file is always in millimetres and degrees, a figure to a row, and says whether the scale is confirmed.";
        FillTableChosen();
    }

    /// <summary>The chosen row's part under the table.</summary>
    private void FillTableChosen()
    {
        Annotation? feature = TableChosenFeature();
        _tableChosen.Visible = feature != null;
        if (feature == null)
        {
            _tableName.Visible = false;
            return;
        }
        bool editable = _modelPanel.MenuFor(feature.Id).Any(m => m.Id == ModelPanel.MenuDelete);
        string name = feature.Name.Trim().Length > 0 ? feature.Name.Trim() : "(no name yet)";
        _tableChosenTitle.Text = $"{name}   ·   {MeasurementTable.KindOf(feature)}";
        _tableChosenFigures.Text = _modelPanel.DetailsOf(feature);
        _tableChosenFigures.Visible = _tableChosenFigures.Text.Length > 0;
        _tableRename.Visible = editable;
        _tableDelete.Visible = editable;
        _tablePlaceAgain.Visible = _modelPanel.MenuFor(feature.Id).Any(m => m.Id == ModelPanel.MenuPlaceAgain);
        if (!_tableName.HasFocus() && _tableName.Text != feature.Name) _tableName.Text = feature.Name;
        if (!_tableNoteField.HasFocus() && _tableNoteField.Text != feature.Note) _tableNoteField.Text = feature.Note;
        _tableNoteField.Editable = editable;
        _tableNoteField.Visible = editable || feature.Note.Trim().Length > 0;
        _tableChosenNote.Visible = _tableNoteField.Visible;
    }

    /// <summary>A row was clicked: it is chosen, on the bone as in the list, and its figures and note are shown under the table.</summary>
    private void TableRowPicked(string id)
    {
        if (id == _tableChosenId) return;
        _tableChosenId = id;
        _tableName.Visible = false;
        if (_modelPanel.SelectedId != id) _modelPanel.Select(id);
        FillTableChosen();
    }

    /// <summary>For tests: whether the table's window, its title bar included, lies inside the app's window.</summary>
    private bool TableFitsInWindow()
    {
        if (_tableWindow == null) return false;
        Vector2 room = GetViewport().GetVisibleRect().Size;
        int title = _tableWindow.GetThemeConstant("title_height");
        return _tableWindow.Position.Y - title >= 0 && _tableWindow.Position.Y + _tableWindow.Size.Y <= room.Y
            && _tableWindow.Position.X >= 0 && _tableWindow.Position.X + _tableWindow.Size.X <= room.X;
    }

    /// <summary>A row was double-clicked (or Go to it): go to its feature.</summary>
    private void TableRowChosen(int row)
    {
        if (row < 0 || row >= _tableRows.Count) return;
        _tableChosenId = _tableRows[row];
        _modelPanel.Select(_tableRows[row], focus: true);
        FillTableChosen();
    }

    /// <summary>Put every figure (of every feature, or of those given) on the clipboard.</summary>
    private void CopyFigures(IEnumerable<Annotation>? features = null)
    {
        DisplayServer.ClipboardSet(MeasurementText('\t', features));
        LessonSaw("figures copied");
    }

    /// <summary>Every figure (of every feature, or of those given), one to a row, in millimetres and degrees: comma-separated for a file, tab-separated for the clipboard.</summary>
    private string MeasurementText(char separator, IEnumerable<Annotation>? features = null)
    {
        string scan = _specimenOnShow != null ? ScanListName(_specimenOnShow) : "";
        ModelScale scale = _modelPanel.Model?.Product.Scale ?? new ModelScale();
        return MeasurementTable.Csv(scan, (features ?? TableFeatures()).ToList(), MarkSurface, _modelPanel.Model?.Views.Orientation, Measure.ModelScale, scale.Confirmed,
            a => _annotationLayer.OutlineOf(a, _surface), a => AnnotationLayer.FitOf(a, MarkSurface), separator);
    }

    private void AskWhereToSaveTable()
    {
        if (_specimenOnShow == null || !IsInsideTree()) return;
        if (_tableDialog == null)
        {
            _tableDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Title = "Save the measurements",
                Filters = new[] { "*.csv ; Measurements, in millimetres and degrees (CSV)" },
                Size = new Vector2I(900, 600),
            };
            _tableDialog.FileSelected += path => SaveMeasurementTable(path);
            AddChild(_tableDialog);
        }
        _tableDialog.CurrentFile = $"{_specimenOnShow.Id}-measurements.csv";
        _tableDialog.PopupCentered();
    }

    /// <summary>
    /// Write the table to a CSV file (".csv" is added when the name has no
    /// ending). It starts with the mark that tells a spreadsheet the text is
    /// UTF-8, since names and notes may hold any letter. Returns false when it
    /// could not be written; either way the person is told.
    /// </summary>
    private bool SaveMeasurementTable(string path)
    {
        if (_specimenOnShow == null) return false;
        if (System.IO.Path.GetExtension(path).Length == 0) path += ".csv";
        string text = MeasurementText(',');
        try
        {
            System.IO.File.WriteAllText(path, text, new System.Text.UTF8Encoding(true));
        }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            Notice("The measurements could not be saved. " + e.Message);
            return false;
        }
        int rows = text.Count(c => c == '\n') - 1;
        Notice($"Saved {System.IO.Path.GetFileName(path)}: {rows} row{(rows == 1 ? "" : "s")}, one for each figure and each point's position, in millimetres and degrees."
            + (_modelPanel.Model?.Product.Scale is { Confirmed: false } ? "\n\nThis scan's scale is not confirmed, so the sizes in the file may be wrong." : ""));
        return true;
    }
}
