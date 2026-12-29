// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones.Library;

/// <summary>
/// The window where colours are managed: the colour each source of scans
/// is shown in, and the person's own colour codes (for ailments, or
/// anything else they want to tell scans apart by). When a scan is on
/// show, its codes can be ticked here too. The colours appear beside
/// scans in the bone list and in the bookmarks.
/// </summary>
public partial class ColourCodesWindow : Window
{
    /// <summary>A colour, a name, a code or what a scan carries was changed here: save it and draw the lists again.</summary>
    public event Action? Changed;

    private ScanMarks _marks = new();
    private IReadOnlyList<(string Source, string Count)> _sourcesNow = Array.Empty<(string, string)>();
    private string _scan = "", _scanName = "";
    private Label _about = null!;
    private VBoxContainer _sources = null!, _codes = null!;
    private LineEdit _newName = null!;

    public ColourCodesWindow()
    {
        Title = "Colour codes";
        Size = new Vector2I(640, 680);
        MinSize = new Vector2I(420, 320);
        Unresizable = false;
        Transient = true;
        Visible = false;
        CloseRequested += Hide;
    }

    public override void _Ready()
    {
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backing);
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 10);
        AddChild(Ui.Padded(column));

        _about = Ui.Text("", 14, dim: true);
        column.AddChild(_about);

        ScrollContainer scroll = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        VBoxContainer rows = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(rows);

        rows.AddChild(Heading("Where scans are from"));
        rows.AddChild(Ui.Text("Each source has a colour, given by the app. Press a colour to change it.", 13, dim: true));
        _sources = new VBoxContainer();
        _sources.AddThemeConstantOverride("separation", 6);
        rows.AddChild(_sources);

        rows.AddChild(new HSeparator());
        rows.AddChild(Heading("Your colour codes"));
        rows.AddChild(Ui.Text("Codes of your own, for ailments or anything else: a fracture, arthritis, \"for the exam\". Put a code on a scan by right-clicking the scan in a list, or by ticking it here for the scan on show.", 13, dim: true));
        _codes = new VBoxContainer();
        _codes.AddThemeConstantOverride("separation", 6);
        rows.AddChild(_codes);

        HBoxContainer adding = new();
        adding.AddThemeConstantOverride("separation", 8);
        rows.AddChild(adding);
        _newName = new LineEdit { PlaceholderText = "Name of a new code", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 40f), TooltipText = Bones.Ui.Tips.Text("Type a name for a new colour code and press Enter") };
        _newName.TextSubmitted += _ => AddFromBox();
        adding.AddChild(_newName);
        adding.AddChild(Ui.Button("Add a code", "Make a new colour code with this name. It is given a colour, which you can change", AddFromBox, 130f));

        HBoxContainer buttons = new() { Alignment = BoxContainer.AlignmentMode.End };
        column.AddChild(buttons);
        buttons.AddChild(Ui.Button("Close", "Close this window. Changes are kept as they are made", Hide, 110f));
        Fill();
    }

    private static Label Heading(string text)
    {
        Label label = new() { Text = text };
        Bones.Ui.Look.FontSize(label, 17);
        return label;
    }

    /// <summary>Show the window for these marks. <paramref name="scanId"/> is the scan on show, if any, whose codes can be ticked.</summary>
    public void Open(ScanMarks marks, IReadOnlyList<(string Source, string Count)> sources, string scanId, string scanName)
    {
        _marks = marks;
        _sourcesNow = sources;
        _scan = scanId;
        _scanName = scanName;
        if (_sources != null) Fill();
        if (IsInsideTree()) PopupCentered();
    }

    private void Fill()
    {
        _about.Text = _scan.Length > 0
            ? $"Colours are shown beside scans in the bone list and in the bookmarks. On show: {_scanName}."
            : "Colours are shown beside scans in the bone list and in the bookmarks.";
        foreach (Node child in _sources.GetChildren()) { _sources.RemoveChild(child); child.QueueFree(); }
        foreach (Node child in _codes.GetChildren()) { _codes.RemoveChild(child); child.QueueFree(); }

        foreach ((string source, string count) in _sourcesNow)
        {
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 10);
            string name = source;
            row.AddChild(Picker(_marks.SourceColour(source), $"The colour shown beside what is from {source}", colour => _marks.SetSourceColour(name, colour)));
            Label label = new() { Text = $"{source}  ({count})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true, VerticalAlignment = VerticalAlignment.Center };
            Bones.Ui.Look.FontSize(label, 15);
            row.AddChild(label);
            _sources.AddChild(row);
        }
        if (_sourcesNow.Count == 0) _sources.AddChild(Ui.Text("No scans yet.", 14, dim: true));

        foreach (ColourCode code in _marks.Codes)
        {
            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 10);
            string id = code.Id;
            row.AddChild(Picker(code.Colour, "The colour of this code", colour => _marks.SetColour(id, colour)));
            LineEdit name = new() { Text = code.Name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 38f), TooltipText = Bones.Ui.Tips.Text("The code's name. Type another and press Enter") };
            void Rename()
            {
                if (_marks.Rename(id, name.Text)) Changed?.Invoke();
                name.Text = _marks.Find(id)?.Name ?? name.Text;
            }
            name.TextSubmitted += _ => Rename();
            name.FocusExited += Rename;
            row.AddChild(name);
            if (_scan.Length > 0)
            {
                CheckBox on = new() { Text = "On this scan", ButtonPressed = _marks.Has(_scan, id), FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text($"Mark the scan on show ({_scanName}) with this code") };
                on.Toggled += pressed => { if (_marks.Assign(_scan, id, pressed)) Changed?.Invoke(); };
                row.AddChild(on);
            }
            row.AddChild(Ui.Button("Delete", "Delete this code. It comes off every scan that carries it; the scans themselves are not touched", () => RemoveCode(id), 84f));
            _codes.AddChild(row);
        }
        if (_marks.Codes.Count == 0) _codes.AddChild(Ui.Text("None yet. Type a name below and press \"Add a code\".", 14, dim: true));
    }

    private ColorPickerButton Picker(string colour, string tip, Func<string, bool> set)
    {
        ColorPickerButton picker = new()
        {
            Color = Bones.Ui.Swatches.ColourOf(colour),
            EditAlpha = false,
            CustomMinimumSize = new Vector2(56f, 38f),
            TooltipText = Bones.Ui.Tips.Text(tip + ". Press to choose another"),
            FocusMode = Control.FocusModeEnum.None,
        };
        bool changed = false;
        picker.ColorChanged += chosen => changed |= set("#" + chosen.ToHtml(false));
        // The lists are drawn again once the colour is settled, not at every step on the way.
        picker.PopupClosed += () =>
        {
            if (!changed) return;
            changed = false;
            Changed?.Invoke();
        };
        return picker;
    }

    private void AddFromBox()
    {
        if (_newName.Text.Trim().Length == 0) return;
        AddCode(_newName.Text);
        _newName.Text = "";
    }

    // ---- What the window does, also for tests ------------------------------------

    /// <summary>Make a new code, as typing its name and pressing "Add a code" does.</summary>
    public ColourCode AddCode(string name, string colour = "")
    {
        ColourCode code = _marks.Add(name, colour);
        Fill();
        Changed?.Invoke();
        return code;
    }

    /// <summary>Delete a code, as its "Delete" button does.</summary>
    public bool RemoveCode(string id)
    {
        if (!_marks.Remove(id)) return false;
        Fill();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Give a source another colour, as choosing one with its button does.</summary>
    public bool SetSourceColour(string source, string colour)
    {
        if (!_marks.SetSourceColour(source, colour)) return false;
        Fill();
        Changed?.Invoke();
        return true;
    }

    /// <summary>The sources listed, and how many codes.</summary>
    public IReadOnlyList<string> SourcesListed => _sourcesNow.Select(s => s.Source).ToList();
    public string CountListed(string source) => _sourcesNow.FirstOrDefault(s => s.Source == source).Count ?? "";
    public int CodesListed => _marks.Codes.Count;
}
