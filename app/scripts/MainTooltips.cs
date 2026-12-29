// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bones;

/// <summary>
/// Tooltip coverage (R-60): every control a person can act on, and every
/// line of every menu, has a tooltip, given through Bones.Ui.Tips. The
/// self-test walks the whole window, its own windows and every menu that
/// has been made, and fails on any without one.
/// </summary>
public partial class Main
{
    // ---- The switch (2026-12-10): every tooltip on, or every one off -----------------

    private const string TooltipsLineTip = "Tooltips like this one, on every button, control and menu line, on or off. Off, none shows anywhere in Bones until this is ticked again (the model's right-click, Display and Help have this line, and Preferences the same switch)";

    /// <summary>Tooltips show (as Bones starts), or none does anywhere in the app. Kept with the preferences.</summary>
    private bool _tooltipsOn = true;
    private bool _tooltipsWatched;
    /// <summary>How many tooltips were kept from showing since the app started. For tests.</summary>
    private int _tooltipsKeptBack;

    /// <summary>Turn every tooltip on or off: the model's right-click, Display, Help and Preferences all come here.</summary>
    private void SetTooltipsShown(bool on)
    {
        _tooltipsOn = on;
        WatchTooltips();
        if (!_layoutLoading) SaveLayout();
        if (_bar != null) RefreshViewTicks();
    }

    /// <summary>
    /// Every control keeps its tooltip's words whether they show or not (the
    /// tests read them, and they come back the moment the switch is on again):
    /// what is kept back is the small window the engine makes to show them, as
    /// it is made.
    /// </summary>
    private void WatchTooltips()
    {
        if (_tooltipsWatched || !IsInsideTree()) return;
        _tooltipsWatched = true;
        GetTree().NodeAdded += TooltipMade;
    }

    private void TooltipMade(Node node)
    {
        if (node is not PopupPanel panel || panel.ThemeTypeVariation.ToString() != "TooltipPanel") return;
        if (_tooltipsOn)
        {
            EndTooltipWithHelp(panel);
            return;
        }
        _tooltipsKeptBack++;
        // Nothing of it is drawn, and it is put away as soon as the engine has shown it.
        panel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        foreach (Control inner in panel.GetChildren().OfType<Control>()) inner.Modulate = new Color(1f, 1f, 1f, 0f);
        panel.VisibilityChanged += () =>
        {
            if (!IsInstanceValid(panel) || !panel.Visible) return;
            Callable.From(() =>
            {
                if (IsInstanceValid(panel) && panel.Visible) panel.Hide();
            }).CallDeferred();
        };
    }

    /// <summary>Every node under one, the windows of the app included (but not a control's own inner parts).</summary>
    private static IEnumerable<Node> EveryNodeUnder(Node under)
    {
        foreach (Node child in under.GetChildren())
        {
            yield return child;
            foreach (Node inner in EveryNodeUnder(child)) yield return inner;
        }
    }

    /// <summary>
    /// Whether a person can act on a control: a button of any kind, a field,
    /// a slider or number box, a list or tree, a row of tabs, or one of the
    /// app's own controls that takes the pointer (the gyro ball, the light
    /// ball, the colour map's key, Spin's dial…).
    /// </summary>
    private static bool ActedOn(Control control) =>
        control.MouseFilter != Control.MouseFilterEnum.Ignore && (control is BaseButton or LineEdit or TextEdit or SpinBox or Slider or Tree or ItemList or TabBar
            // One of the app's own controls that takes the pointer itself; one that holds other controls is a panel, not a thing acted on.
            || (control.GetType().Namespace?.StartsWith("Bones") == true && control.MouseFilter == Control.MouseFilterEnum.Stop && control is not Container
                && !control.GetChildren().OfType<Control>().Any()));

    /// <summary>Every menu made so far: those that are nodes of their own, and those a menu button holds.</summary>
    private List<PopupMenu> EveryMenu()
    {
        List<PopupMenu> menus = EveryNodeUnder(this).OfType<PopupMenu>().ToList();
        foreach (MenuButton button in EveryNodeUnder(this).OfType<MenuButton>())
        {
            PopupMenu popup = button.GetPopup();
            if (!menus.Contains(popup)) menus.Add(popup);
            menus.AddRange(EveryNodeUnder(popup).OfType<PopupMenu>().Where(m => !menus.Contains(m)));
        }
        return menus;
    }

    private static string Named(Node node)
    {
        List<string> names = new();
        for (Node? at = node; at != null && at is not Main; at = at.GetParent()) names.Add(at.Name);
        names.Reverse();
        string text = node is Button { Text.Length: > 0 } button ? $" \"{button.Text}\"" : "";
        return string.Join("/", names.TakeLast(4)) + text;
    }

    /// <summary>For the self-test: the controls a person can act on that have no tooltip.</summary>
    private List<string> ControlsWithoutTooltips() =>
        EveryNodeUnder(this).OfType<Control>().Where(c => ActedOn(c) && string.IsNullOrWhiteSpace(c.TooltipText)).Select(Named).ToList();

    /// <summary>For the self-test: the lines of the menus made so far that have no tooltip (separators aside).</summary>
    private List<string> MenuLinesWithoutTooltips()
    {
        List<string> missing = new();
        foreach (PopupMenu menu in EveryMenu())
            for (int i = 0; i < menu.ItemCount; i++)
                if (!menu.IsItemSeparator(i) && string.IsNullOrWhiteSpace(menu.GetItemTooltip(i)))
                    missing.Add($"{Named(menu)}: \"{menu.GetItemText(i)}\"");
        return missing;
    }

    /// <summary>How many menus and lines the check looked at, for the test's message.</summary>
    private (int Menus, int Lines, int Controls) TooltipsLookedAt()
    {
        List<PopupMenu> menus = EveryMenu();
        return (menus.Count, menus.Sum(m => Enumerable.Range(0, m.ItemCount).Count(i => !m.IsItemSeparator(i))), EveryNodeUnder(this).OfType<Control>().Count(ActedOn));
    }

    /// <summary>The self-test's check: nothing a person can act on is without a tooltip.</summary>
    private void CheckTooltips(System.Action<string, bool> Check, string when)
    {
        // The menus are filled as they open: fill the main ones now, as they stand, so that none is looked at empty.
        FillMenus();
        RefreshDisplayMenus();
        List<string> controls = ControlsWithoutTooltips(), lines = MenuLinesWithoutTooltips();
        (int menus, int menuLines, int acted) = TooltipsLookedAt();
        foreach (string missing in controls) GD.Print("  no tooltip: " + missing);
        foreach (string missing in lines) GD.Print("  no tooltip on a menu line: " + missing);
        Check($"tooltips ({when}): every one of the {acted} controls a person can act on has one{(controls.Count > 0 ? $"; {controls.Count} have none" : "")}", controls.Count == 0 && acted > 50);
        Check($"tooltips ({when}): every line of the {menus} menus made so far ({menuLines} lines) has one{(lines.Count > 0 ? $"; {lines.Count} have none" : "")}", lines.Count == 0 && menuLines > 50);
        WriteInventory(when);
    }

    /// <summary>
    /// R-10's inventory: with "--inventory=<file>" on the command line, the
    /// self-test writes every menu made so far (each line's text, key, tick,
    /// sub-menu and tooltip), every control a person can act on and every
    /// window of the app, as they stand when the check runs. Each check
    /// writes the file again; the last (after every part) has the most.
    /// </summary>
    private void WriteInventory(string when)
    {
        string file = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--inventory="))?["--inventory=".Length..] ?? "";
        if (file.Length == 0) return;
        System.Text.StringBuilder text = new();
        text.AppendLine($"# Inventory ({when})");
        List<PopupMenu> menus = EveryMenu();
        HashSet<PopupMenu> inner = new();
        foreach (PopupMenu menu in menus)
            for (int i = 0; i < menu.ItemCount; i++)
                if (menu.GetItemSubmenuNode(i) is PopupMenu sub) inner.Add(sub);
        void Lines(PopupMenu menu, int depth, HashSet<PopupMenu> seen)
        {
            if (!seen.Add(menu)) return;
            for (int i = 0; i < menu.ItemCount; i++)
            {
                string pad = new string(' ', depth * 2);
                if (menu.IsItemSeparator(i)) { text.AppendLine($"{pad}- ----{(menu.GetItemText(i).Length > 0 ? " " + menu.GetItemText(i) : "")}"); continue; }
                Key key = menu.GetItemAccelerator(i);
                string keys = key != Key.None ? OS.GetKeycodeString(key) : menu.GetItemShortcut(i)?.GetAsText() ?? "";
                string tick = menu.IsItemRadioCheckable(i) ? (menu.IsItemChecked(i) ? "(o) " : "( ) ") : menu.IsItemCheckable(i) ? (menu.IsItemChecked(i) ? "[x] " : "[ ] ") : "";
                PopupMenu? sub = menu.GetItemSubmenuNode(i);
                string tip = menu.GetItemTooltip(i).Replace("\n", " ").Replace("\r", " ");
                text.AppendLine($"{pad}- {tick}{menu.GetItemText(i)}{(sub != null ? " >" : "")} | id {menu.GetItemId(i)} | key {keys} | {(menu.IsItemDisabled(i) ? "disabled | " : "")}tip: {tip}");
                if (sub != null) Lines(sub, depth + 1, seen);
            }
        }
        HashSet<PopupMenu> done = new();
        foreach (PopupMenu menu in menus.Where(m => !inner.Contains(m)))
        {
            text.AppendLine();
            text.AppendLine($"## MENU {Named(menu)}");
            Lines(menu, 0, done);
        }
        WriteBarInventory(text);
        text.AppendLine();
        text.AppendLine("## CONTROLS");
        foreach (Control control in EveryNodeUnder(this).OfType<Control>().Where(ActedOn))
        {
            string words = control switch { Button b => b.Text, LineEdit l => l.PlaceholderText, _ => "" };
            text.AppendLine($"- {Named(control)} | {control.GetType().Name} | text: {words.Replace("\n", " ")} | {(control.IsVisibleInTree() ? "shown" : "hidden")} | tip: {control.TooltipText.Replace("\n", " ").Replace("\r", " ")}");
        }
        text.AppendLine();
        text.AppendLine("## WINDOWS");
        foreach (Window window in EveryNodeUnder(this).OfType<Window>().Where(w => w is not PopupMenu))
            text.AppendLine($"- {Named(window)} | {window.GetType().Name} | title: {window.Title} | size {window.Size.X} x {window.Size.Y}");
        System.IO.File.WriteAllText(file, text.ToString());
        GD.Print($"inventory written to {file} ({when})");
    }
}
