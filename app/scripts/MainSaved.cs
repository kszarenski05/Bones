// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using Godot;

namespace Bones;

/// <summary>
/// Saved, or modified (2026-12-10): a mark on the scan's title line
/// that says whether everything about the scan on show is on disk. Bones
/// saves by itself: a change is written as it is made, and the scan's own
/// file is brought up to date a moment later. Between the two, and whenever
/// a write could not be done, the mark is a red ✗ and reads as a link that
/// saves now; otherwise it is a green ✓.
/// </summary>
public partial class Main
{
    private enum SavedState { Nothing, Saved, Modified, Failed }

    private static readonly Color SavedGreen = new("#3ddc97"), ModifiedRed = new("#ff5a5f");

    private Button _savedMark = null!;
    private SavedState _savedShown = SavedState.Nothing;
    /// <summary>Why the scan's file could not be brought up to date, when it could not; empty otherwise.</summary>
    private string _embedProblem = "";

    private void BuildSavedMark(Container row)
    {
        _savedMark = new Button
        {
            Name = "SavedMark", Flat = true, FocusMode = Control.FocusModeEnum.None, Visible = false,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin, MouseDefaultCursorShape = Control.CursorShape.Arrow,
            TooltipText = Bones.Ui.Tips.Text("Whether everything about the scan on show is saved"),
        };
        Bones.Ui.Look.FontSize(_savedMark, 14);
        foreach (string state in new[] { "normal", "hover", "pressed", "disabled", "focus" })
            _savedMark.AddThemeStyleboxOverride(state, Bones.Ui.Look.Nothing(6, 3, 6, 3));
        _savedMark.Pressed += () => SaveNow();
        row.AddChild(_savedMark);
    }

    /// <summary>How the scan on show stands: nothing to say with no scan on show.</summary>
    private SavedState SavedNow()
    {
        if (_specimenOnShow == null || _modelPanel?.Model == null) return SavedState.Nothing;
        if (_modelPanel.SaveProblem.Length > 0 || _embedProblem.Length > 0) return SavedState.Failed;
        return _embedAt >= 0 ? SavedState.Modified : SavedState.Saved;
    }

    /// <summary>Write everything about the scan on show now: its marks and settings, then its own file. Returns whether all of it is on disk after.</summary>
    private bool SaveNow()
    {
        if (_specimenOnShow == null || _modelPanel?.Model == null) return false;
        if (_modelPanel.IsPainting) _modelPanel.StrokeEnded();
        bool kept = _modelPanel.SaveNow();
        _embedProblem = "";
        if (kept && _embedAt >= 0) EmbedFeaturesNow();
        PollSaved();
        return SavedNow() == SavedState.Saved;
    }

    private void PollSaved()
    {
        if (_savedMark == null) return;
        SavedState state = SavedNow();
        if (state == _savedShown) return;
        _savedShown = state;
        _savedMark.Visible = state != SavedState.Nothing;
        bool saved = state == SavedState.Saved;
        _savedMark.Text = state switch
        {
            SavedState.Saved => "✓ Saved",
            SavedState.Modified => "✗ Modified · Save now",
            SavedState.Failed => "✗ Not saved · Save now",
            _ => "",
        };
        Color colour = saved ? SavedGreen : ModifiedRed;
        foreach (string name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" }) _savedMark.AddThemeColorOverride(name, colour);
        _savedMark.MouseDefaultCursorShape = saved ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand;
        _savedMark.TooltipText = Bones.Ui.Tips.Text(state switch
        {
            SavedState.Saved => "Everything about this scan is saved: its marks, notes, measurements and set-up, and the scan's own file is up to date. Bones saves by itself as you work",
            SavedState.Modified => "This scan has changes its own file does not hold yet. Bones writes them by itself a moment after you stop; click to save now",
            SavedState.Failed => "A change to this scan could not be written"
                + (_modelPanel.SaveProblem.Length > 0 ? " (" + _modelPanel.SaveProblem + ")" : _embedProblem.Length > 0 ? " (" + _embedProblem + ")" : "")
                + ". Click to try again; if it goes on, check that the scan's folder can be written to and that the disk is not full",
            _ => "Whether everything about the scan on show is saved. No scan is on show",
        });
    }
}
