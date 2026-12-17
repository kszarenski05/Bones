// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
namespace Bones.Ui;

/// <summary>
/// Every tooltip in the app is given through here (R-60 of the rework
/// plan): one place that decides how a tooltip reads. A switch for
/// tooltips, the key a control answers to, and a pointer to the help
/// ("F1 for more") belong here when they come; for now the words are given
/// as written. The self-test checks that every control a person can act on,
/// and every line of every menu, has one.
/// </summary>
public static class Tips
{
    /// <summary>A tooltip's words, as shown.</summary>
    public static string Text(string? words) => words ?? "";

    /// <summary>Give the line of a menu with this id its tooltip.</summary>
    public static void Line(Godot.PopupMenu menu, int id, string words)
    {
        int at = menu.GetItemIndex(id);
        if (at >= 0) menu.SetItemTooltip(at, Text(words));
    }

    /// <summary>Give the line of a menu at this place its tooltip (for lines that have no id of their own).</summary>
    public static void LineAt(Godot.PopupMenu menu, int at, string words)
    {
        if (at >= 0 && at < menu.ItemCount) menu.SetItemTooltip(at, Text(words));
    }
}
