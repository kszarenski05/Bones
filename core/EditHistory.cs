// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;

namespace Bones.Core;

/// <summary>
/// Changes that can be taken back and put back again. Each step keeps the
/// whole state as it was before the change, as text, so taking a step back
/// can never leave things half-changed.
/// </summary>
public sealed class EditHistory
{
    /// <summary>The most steps kept. Older ones are forgotten.</summary>
    public const int Limit = 100;

    private readonly List<(string What, string State)> _undo = new();
    private readonly List<(string What, string State)> _redo = new();
    private string _run = "";

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    /// <summary>What the next undo would take back, in a few words.</summary>
    public string UndoWhat => CanUndo ? _undo[^1].What : "";
    /// <summary>What the next redo would put back, in a few words.</summary>
    public string RedoWhat => CanRedo ? _redo[^1].What : "";
    public int Steps => _undo.Count;

    /// <summary>
    /// A change is about to be made: keep the state as it is now.
    /// Changes in a row that give the same run (typing a name letter by
    /// letter, say) count as one step.
    /// </summary>
    public void Record(string what, string before, string run = "")
    {
        _redo.Clear();
        if (run.Length > 0 && run == _run && _undo.Count > 0) return;
        _undo.Add((what, before));
        if (_undo.Count > Limit) _undo.RemoveAt(0);
        _run = run;
    }

    /// <summary>The next change starts a new step, even if it is of the same kind as the last.</summary>
    public void EndRun() => _run = "";

    /// <summary>Take the last step back. Give the state as it is now; get the state to return to, or null if there is nothing to take back.</summary>
    public string? Undo(string current)
    {
        if (!CanUndo) return null;
        (string what, string state) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add((what, current));
        _run = "";
        return state;
    }

    /// <summary>Put back the step last taken back.</summary>
    public string? Redo(string current)
    {
        if (!CanRedo) return null;
        (string what, string state) = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add((what, current));
        _run = "";
        return state;
    }

    /// <summary>Forget every step after the first <paramref name="steps"/>, and anything waiting to be put back.</summary>
    public void TrimTo(int steps)
    {
        if (steps < 0) steps = 0;
        if (steps < _undo.Count) _undo.RemoveRange(steps, _undo.Count - steps);
        _redo.Clear();
        _run = "";
    }

    public void Clear() => TrimTo(0);
}
