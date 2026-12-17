// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using Bones.Core;
using Godot;

namespace Bones.Library;

/// <summary>
/// A small window for adding a website to the list under "Finding more
/// scans", or changing one: its name, its address, and what to look for
/// there (D-091).
/// </summary>
public partial class SiteWindow : Window
{
    private LineEdit _name = null!, _address = null!;
    private TextEdit _about = null!;
    private Label _intro = null!, _problem = null!;
    private Button _save = null!;
    /// <summary>What saving does: returns a problem in a sentence, or "" once saved.</summary>
    private Func<Site, string> _onSave = _ => "";

    public SiteWindow()
    {
        Title = "A site to find scans";
        Size = new Vector2I(620, 470);
        MinSize = new Vector2I(480, 400);
        Exclusive = true;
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
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 8);
        AddChild(Ui.Padded(column));
        _intro = Ui.Text("", 14, dim: true);
        column.AddChild(_intro);
        column.AddChild(Ui.Text("Name", 14));
        _name = new LineEdit { Name = "SiteName", PlaceholderText = "MorphoSource", MaxLength = SiteBook.LongestName, TooltipText = Bones.Ui.Tips.Text("The site's name, as the list shows it") };
        Bones.Ui.Look.FontSize(_name, 15);
        _name.TextSubmitted += _ => Save();
        column.AddChild(_name);
        column.AddChild(Ui.Text("Address", 14));
        _address = new LineEdit { Name = "SiteAddress", PlaceholderText = "https://www.morphosource.org/", MaxLength = SiteBook.LongestAddress, TooltipText = Bones.Ui.Tips.Text("The site's web address, beginning https://. The name is a link to it") };
        Bones.Ui.Look.FontSize(_address, 15);
        _address.TextSubmitted += _ => Save();
        column.AddChild(_address);
        column.AddChild(Ui.Text("What to look for there (optional)", 14));
        _about = new TextEdit
        {
            Name = "SiteAbout",
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, 96),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            PlaceholderText = "CT scans of human bone; check each scan's licence on its page.",
            TooltipText = Bones.Ui.Tips.Text("A sentence or two on what is worth looking for at this site, shown under its name"),
        };
        Bones.Ui.Look.FontSize(_about, 14);
        column.AddChild(_about);
        _problem = Ui.Text("", 14);
        _problem.Visible = false;
        column.AddChild(_problem);
        HBoxContainer buttons = new() { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        buttons.AddChild(Ui.Button("Cancel", "Close this window without changing the list", Hide, 110f));
        _save = Ui.Button("Save", "Put the site on the list as typed", () => Save(), 120f);
        buttons.AddChild(_save);
    }

    /// <summary>Open the window with a site's details (empty to add one), saying where it will be kept.</summary>
    public void Open(string title, Site site, string intro, Func<Site, string> onSave)
    {
        Title = title;
        _onSave = onSave;
        _intro.Text = intro;
        _name.Text = site.Name;
        _address.Text = site.Address;
        _about.Text = site.About;
        _problem.Visible = false;
        if (IsInsideTree())
        {
            PopupCentered();
            _name.CallDeferred(Control.MethodName.GrabFocus);
        }
    }

    /// <summary>For the self-test: type a site's details, as a person would.</summary>
    public void Type(Site site)
    {
        _name.Text = site.Name;
        _address.Text = site.Address;
        _about.Text = site.About;
    }

    /// <summary>The problem shown in the window, or "".</summary>
    public string Problem => _problem.Visible ? _problem.Text : "";

    /// <summary>Save the site as typed: close the window, or say what is wrong and stay open. Returns the problem, or "".</summary>
    public string Save()
    {
        string problem = _onSave(new Site { Name = _name.Text, Address = _address.Text, About = _about.Text });
        _problem.Text = problem;
        _problem.Visible = problem.Length > 0;
        if (problem.Length == 0) Hide();
        return problem;
    }
}
