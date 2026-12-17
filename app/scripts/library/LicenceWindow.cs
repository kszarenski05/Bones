// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using Bones.Core;
using Godot;

namespace Bones.Library;

/// <summary>
/// Help › Licence and usage…: how Bones may be used, copied, shared and
/// changed, in plain words; who its authors are and how they must be
/// credited; what the terms do not cover (the parts others made, under
/// their own licences); and the licence itself in full, as it comes with
/// the app.
/// </summary>
public partial class LicenceWindow : Window
{
    /// <summary>Opens a web address. Replaced in test runs, which must not open a browser.</summary>
    public Action<string> OpenLink { get; set; } = address => OS.ShellOpen(address);

    /// <summary>Where the licence's full text is kept in the app.</summary>
    public const string LicenceFile = "res://licences/" + Authorship.LicenceFileName;

    private VBoxContainer _rows = null!;
    private ScrollContainer _scroll = null!;
    private TextEdit? _fullText;
    private readonly List<string> _links = new();
    private readonly List<string> _headings = new();

    /// <summary>Every web address the page links to, in order.</summary>
    public IReadOnlyList<string> Links => _links;
    /// <summary>The page's headings, in order.</summary>
    public IReadOnlyList<string> Headings => _headings;
    /// <summary>Every word on the page but the licence's full text, for checks.</summary>
    public string PageText { get; private set; } = "";
    /// <summary>The licence's full text as shown.</summary>
    public string FullText => _fullText?.Text ?? "";
    /// <summary>The licence's file was found in the app and shown.</summary>
    public bool LicenceFound { get; private set; }

    public LicenceWindow()
    {
        Title = "Licence and usage";
        Size = new Vector2I(900, 720);
        MinSize = new Vector2I(640, 480);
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
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 10);
        AddChild(Ui.Padded(column));
        _scroll = new ScrollContainer { Name = "Page", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(_scroll);
        _rows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 8);
        _scroll.AddChild(_rows);
        HBoxContainer buttons = new() { Alignment = BoxContainer.AlignmentMode.End };
        column.AddChild(buttons);
        buttons.AddChild(Ui.Button("Close", "Close this window", Hide, 110f));
    }

    /// <summary>
    /// Fill the page and show it. <paramref name="contributors"/> are the
    /// contributing authors; <paramref name="thirdParty"/> the parts others
    /// made that come with the app, each a line with its licence.
    /// </summary>
    public void Open(IReadOnlyList<string> contributors, IReadOnlyList<string> thirdParty)
    {
        Fill(contributors, thirdParty);
        PopupCentered();
        _scroll.ScrollVertical = 0;
    }

    private void Fill(IReadOnlyList<string> contributors, IReadOnlyList<string> thirdParty)
    {
        foreach (Node child in _rows.GetChildren()) child.QueueFree();
        _links.Clear();
        _headings.Clear();
        System.Text.StringBuilder words = new();

        void Heading(string text)
        {
            if (_headings.Count > 0) _rows.AddChild(new HSeparator());
            Label label = Ui.Text(text, 19);
            Bones.Ui.Look.MakeStrong(label);
            _rows.AddChild(label);
            _headings.Add(text);
            words.AppendLine(text);
        }
        void Words(string text, int size = 15, bool dim = false)
        {
            _rows.AddChild(Ui.Text(text, size, dim));
            words.AppendLine(text);
        }

        Heading("Bones");
        Words(Authorship.CopyrightLine + ".");
        Words($"Bones is free. It is given away under the {Authorship.LicenceName} licence ({Authorship.LicenceShortName}), "
            + "with the authors' terms for credit below. This page puts the terms in plain words; the licence in full, at the foot of the page, is what counts.");
        HBoxContainer licenceLinks = new();
        licenceLinks.AddThemeConstantOverride("separation", 18);
        licenceLinks.AddChild(Link("The licence's page", Authorship.LicencePage));
        licenceLinks.AddChild(Link("Its legal code", Authorship.LicenceCodePage));
        _rows.AddChild(licenceLinks);

        Heading("You may");
        Words("•  Use Bones to study, teach and research: on your own, or at a school, college, university, hospital or library.\n"
            + "•  Copy it and give it to others, free of charge.\n"
            + "•  Change it, and share what you changed, on these same terms.");

        Heading("You may not");
        Words("•  Sell Bones, or any part of it its authors made: its program, its code, its help, its data, or what they added to the scans (their marks, features and settings), alone or inside anything else.\n"
            + "•  Charge for a copy of it, for access to it, or for a service that offers it, or use it, or anything made from it, mainly for commercial advantage or for payment.\n"
            + "•  Remove or change the authors' names, the copyright notice, this notice or the licence, or share Bones or a changed version on any other terms.\n"
            + "•  Suggest that the authors support you or what you made from it.");

        Heading("The authors, and how they are credited");
        Words("Original authors: " + Authorship.OriginalAuthors);
        Words(contributors.Count > 0 ? "Contributing authors: " + string.Join(", ", contributors) : "Contributing authors: none yet.");
        Words("The original authors ask for credit in this way, under the licence's terms for attribution (its section 3), and every copy and every changed version must give it:\n"
            + $"•  About Bones (or, where a version has no such window, the first page of its documentation) names the original authors, \"{Authorship.OriginalAuthors}\", first and in full.\n"
            + "•  Anyone else who has contributed is listed beneath them as a contributing author, never above them or in their place.\n"
            + "•  The copyright notice, this notice, the licence and the credit lines of the parts listed below are kept, and any change made is said.");

        Heading("Contributing");
        Words("Contributions are welcome, on the same terms everyone gets: by contributing you share your work under this licence "
            + "and confirm it is yours to share. Each contributing author is named in CONTRIBUTORS.txt and in About Bones, beneath the original authors.");
        Words("A request, not a condition: if you share a changed version of Bones, please publish its source with it, and offer your improvements back to the project, so that every student gets them.");

        Heading("What these terms do not cover");
        Words("Parts made by others come with the app under their own licences, which travel with them. Nothing here limits what those licences allow: "
            + "those parts may be used as their own licences say (the scans themselves, for instance, as their CC BY licences say), while Bones itself, "
            + "as a whole and in every part its authors made, may not be sold.");
        foreach (string part in thirdParty) Words("•  " + part, 14);

        Heading("Anything else");
        Words("Anything these terms do not allow, selling above all, needs the original authors' permission in writing. "
            + "Without it, the licence ends for anyone who breaks its terms (its section 6).");

        Heading("No warranty; not for clinical use");
        Words("Bones is a study aid. It comes as it is, without warranty of any kind (the licence's section 5). It is not a medical device: "
            + "nothing it shows is for diagnosing or treating anyone.");

        Heading("The licence in full");
        string full = FileAccess.FileExists(LicenceFile) ? FileAccess.GetFileAsString(LicenceFile).Trim() : "";
        _fullText = new TextEdit
        {
            Name = "FullText",
            Text = full.Length > 0 ? full : "The licence's text is missing from this copy of the app. It is at " + Authorship.LicenceCodePage,
            Editable = false,
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            CustomMinimumSize = new Vector2(0, 420),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("Bones's licence in full, as it comes with the app. Select text to copy it"),
        };
        Bones.Ui.Look.FontSize(_fullText, 12);
        _rows.AddChild(_fullText);
        LicenceFound = full.Length > 0;
        PageText = words.ToString();
    }

    private LinkButton Link(string text, string address)
    {
        _links.Add(address);
        LinkButton link = new() { Text = text, TooltipText = Bones.Ui.Tips.Text(address), FocusMode = Control.FocusModeEnum.None, Underline = LinkButton.UnderlineMode.Always };
        Bones.Ui.Look.FontSize(link, 14);
        link.Pressed += () => OpenLink(address);
        return link;
    }
}
