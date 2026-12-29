// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Godot;

namespace Bones;

/// <summary>
/// The Facts part of the right edge (Stage 10, piece 10c; page S7 as
/// answered, D-275; boards S7-facts and S7-bone): after the landmark
/// checklist, it follows the mark chosen: the landmark's facts from the
/// collection, by kind, with the line of their sources, then the person's
/// own under YOURS; with no mark chosen, the bone's. "None yet" while the
/// collection has none. The person adds, changes and removes their own in
/// the window Add a fact (kept on this computer with their marks, never in
/// the collection). The collection's facts are written by the team in
/// author mode (S7-write), which comes in the next part of the piece.
/// </summary>
public partial class Main
{
    private const int FactsMenuAddOwn = 1, FactsMenuAddOwnBone = 2, FactsMenuSources = 3, FactsMenuAddCollection = 4, FactsMenuAddCollectionBone = 5;
    /// <summary>A right-click on one of the collection's facts in author mode (S7-write): ids per fact, 10 apart.</summary>
    private const int FactMenuChange = 1, FactMenuRemove = 2, FactMenuChecked = 3;
    /// <summary>The tag on the scan's title line while the collection can be written (S7-write).</summary>
    private static readonly Color AuthorTag = new("#E0A458");
    private Label? _authorTag;
    /// <summary>The collection's facts file written by author mode: the pack's facts.json, or a scratch file for the self-test.</summary>
    private string? _collectionFactsFileOverride;
    private PopupMenu? _factLineMenu;
    private ConfirmationDialog? _factRemoveAsk;
    private string _factRemoveId = "";

    private string CollectionFactsFile() => _collectionFactsFileOverride ?? (_packDirectory.Length > 0 ? System.IO.Path.Combine(_packDirectory, FactsFile.FileName) : "");

    /// <summary>AUTHOR MODE on the scan's title line, after its name (S7-write), shown while the collection can be written.</summary>
    private void BuildAuthorTag(HBoxContainer titleRow)
    {
        _authorTag = new Label
        {
            Name = "AuthorModeTag", Text = "AUTHOR MODE", Visible = false, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Stop,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = Bones.Ui.Tips.Text("Bones started with --author, or from the editor: the collection's scans, marks and facts are written into the pack"),
        };
        Bones.Ui.Look.FontSize(_authorTag, 10);
        Bones.Ui.Look.MakeStrong(_authorTag);
        _authorTag.AddThemeColorOverride("font_color", Bones.Ui.Look.Window);
        _authorTag.AddThemeStyleboxOverride("normal", Bones.Ui.Look.Box(AuthorTag, 3, 2));
        titleRow.AddChild(_authorTag);
    }
    /// <summary>The small key before an attachment: origins red, insertions blue (S7-facts, S7-attach).</summary>
    private static readonly Color OriginColour = new("#E06C6C"), InsertionColour = new("#6C9BE0"), YoursEdge = new("#9CB6E6"), YoursBacking = new("#20252D"), CoreTag = new("#C9B27A");

    private Bones.Ui.Part _factsPart = null!;
    private VBoxContainer _factsBody = null!;
    private Button _factsMenuButton = null!;
    private PopupMenu? _factsMenu;
    private FactSheet? _factsSheet;
    private string _factsKey = "";
    private bool _factsDue;

    /// <summary>The Facts part, after the landmark checklist (S7-facts).</summary>
    private void BuildFactsPart(VBoxContainer parts)
    {
        _factsBody = new VBoxContainer { Name = "Facts" };
        _factsBody.AddThemeConstantOverride("separation", 2);
        _factsPart = NewRightPart("Facts", Padded(_factsBody, 12, 6),
            "What is known about the mark chosen, or the bone with none: what attaches there, what passes, what it meets, what is felt through the skin, what is at risk if it breaks. The collection's facts, each with its source, then your own");
        _factsPart.Name = "FactsPart";
        Label tag = new() { Name = "New", Text = "NEW", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = Bones.Ui.Tips.Text("A new part of the right edge: facts about the bone and its landmarks") };
        Bones.Ui.Look.FontSize(tag, 10);
        Bones.Ui.Look.MakeStrong(tag);
        tag.AddThemeColorOverride("font_color", Bones.Ui.Look.Window);
        tag.AddThemeStyleboxOverride("normal", Bones.Ui.Look.Box(Bones.Ui.Look.Accent, 3, 2));
        _factsPart.AddToHeader(tag);
        tag.GetParent().MoveChild(tag, _factsPart.Heading.GetIndex() + 1);
        _factsPart.AddToHeader(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _factsMenuButton = HeaderButton("⋯", "The facts' menu: add a fact of your own, and the sources of the collection's facts", () => OpenFactsMenu(_factsMenuButton));
        _factsMenuButton.Name = "FactsMenuButton";
        _factsPart.AddToHeader(_factsMenuButton);
        parts.AddChild(_factsPart);
        BuildFactWindow();
        RefreshFacts();
    }

    // ---- Keeping it in step ---------------------------------------------------------------

    /// <summary>The mark chosen, when it is one of the scan's marks or measurements.</summary>
    private Annotation? ChosenMark() =>
        _modelPanel.SelectedId.Length == 0 ? null : _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == _modelPanel.SelectedId);

    /// <summary>Bring the part up to date at the next frame.</summary>
    private void RefreshFactsSoon() => _factsDue = true;

    /// <summary>Each frame: the part follows the scan on show, the mark chosen (and its name), and the facts.</summary>
    private void PollFacts()
    {
        if (_factsPart == null) return;
        Annotation? mark = ChosenMark();
        string key = FactsKeyOf(mark);
        if (_authorTag != null) _authorTag.Visible = IsAuthoring() && _modelPanel.Model != null;
        if (_factsDue || key != _factsKey) RefreshFacts();
    }

    /// <summary>What the part shows depends on: the scan, the mark chosen (its name, kind and whether it is asked about in sessions), the counts of facts, author mode.</summary>
    private string FactsKeyOf(Annotation? mark) =>
        $"{_modelPanel.Model?.Specimen.Id}|{mark?.Id}|{mark?.Name}|{mark?.Kind}|{mark?.Study}|{_pack?.Facts.Count}|{_ownFacts.Facts.Count}|{IsAuthoring()}|{AttachmentsFactsKey()}";

    /// <summary>Fill the part from the facts for the mark chosen, or the bone.</summary>
    private void RefreshFacts()
    {
        if (_factsPart == null) return;
        _factsDue = false;
        Annotation? mark = ChosenMark();
        _factsKey = FactsKeyOf(mark);
        bool writing = IsAuthoring();
        foreach (Node child in _factsBody.GetChildren())
        {
            _factsBody.RemoveChild(child);
            child.QueueFree();
        }
        if (_pack == null || _modelPanel.Model is not { } model)
        {
            _factsSheet = null;
            _factsBody.AddChild(FactsText("No scan is on show.", 13, Bones.Ui.Look.Quiet, "FactsEmpty"));
            _factsPart.Quiet = "";
            return;
        }
        FactSheet sheet = FactSheets.Of(_pack, _ownFacts.Facts, model.Bone, model.Specimen.Id, mark);
        _factsSheet = sheet;
        _factsPart.Quiet = sheet.Summary;
        // The attachments shown and no mark chosen: Facts lists them (10d-2, S7-attach); the bone's facts come back when they are taken off.
        if (AttachmentsListed)
        {
            FillAttachmentsList(_attachmentPlan!, sheet);
            return;
        }

        // Its name (CORE for a landmark of the core syllabus), and the line under it.
        HBoxContainer titleRow = new() { Name = "FactsTitleRow" };
        titleRow.AddThemeConstantOverride("separation", 6);
        Label title = FactsText(sheet.Title, 15, Bones.Ui.Look.Text, "FactsTitle");
        Bones.Ui.Look.MakeStrong(title);
        // As wide as its words, so that CORE sits just after them (S7-facts), but never wider than the part: a long name wraps.
        float wordsWide = Bones.Ui.Look.Strong.GetStringSize(sheet.Title, HorizontalAlignment.Left, -1, Bones.Ui.Look.Px(15)).X + 4f;
        float room = (_modelPanel.Parts.Size.X > 120f ? _modelPanel.Parts.Size.X - 30f : 320f) - (sheet.Core ? 56f : 0f);
        title.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        title.CustomMinimumSize = new Vector2(Mathf.Max(60f, Mathf.Min(wordsWide, room)), 0f);
        titleRow.AddChild(title);
        if (sheet.Core)
        {
            Label core = new() { Name = "Core", Text = "CORE", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Stop,
                TooltipText = Bones.Ui.Tips.Text("A landmark of the core syllabus") };
            Bones.Ui.Look.FontSize(core, 10);
            Bones.Ui.Look.MakeStrong(core);
            core.AddThemeColorOverride("font_color", Bones.Ui.Look.Window);
            core.AddThemeStyleboxOverride("normal", Bones.Ui.Look.Box(CoreTag, 3, 2));
            core.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            titleRow.AddChild(core);
        }
        _factsBody.AddChild(titleRow);
        _factsBody.AddChild(FactsText(sheet.About, 12, Bones.Ui.Look.Quiet, "FactsAbout"));
        if (sheet.Aside.Length > 0) _factsBody.AddChild(FactsText(sheet.Aside, 12, Bones.Ui.Look.Hint, "FactsAside"));

        // ---- From the collection.
        Label fromHeading = FactsHeading("FROM THE COLLECTION", 11, Bones.Ui.Look.Dim, "FromTheCollection", 8);
        if (writing)
        {
            // In author mode: "· you are writing them" after the heading (S7-write).
            HBoxContainer headingRow = new() { Name = "FromTheCollectionRow" };
            headingRow.AddThemeConstantOverride("separation", 5);
            fromHeading.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            fromHeading.AutowrapMode = TextServer.AutowrapMode.Off;
            headingRow.AddChild(fromHeading);
            Label writingWords = FactsText("· you are writing them", 11, Bones.Ui.Look.Dim, "YouAreWriting");
            writingWords.CustomMinimumSize = fromHeading.CustomMinimumSize;
            writingWords.VerticalAlignment = VerticalAlignment.Bottom;
            headingRow.AddChild(writingWords);
            _factsBody.AddChild(headingRow);
        }
        else _factsBody.AddChild(fromHeading);
        if (sheet.Collection.Count == 0)
        {
            string none = _pack.Facts.Count == 0 ? (writing ? "None yet: each fact you add to the collection needs its source." : "None yet. The team writes the collection's facts in author mode, each with its source.")
                : sheet.ForMark ? "None yet for this landmark." : "None yet for this bone.";
            _factsBody.AddChild(FactsText(none, 12, Bones.Ui.Look.Quiet, "CollectionNone"));
        }
        int lineNumber = 0;
        foreach (FactSheetGroup group in sheet.Collection)
        {
            _factsBody.AddChild(FactsHeading(group.Heading, 10, Bones.Ui.Look.Quiet, "Heading_" + (group.Kind.Length > 0 ? group.Kind : "on_bone"), 6));
            foreach (FactSheetLine line in group.Lines)
            {
                // ON THIS BONE's count of attachments: "· Show them on the bone" after it, while they are off (S7-bone).
                bool attachmentsCount = group.Kind.Length == 0 && line.Facts.Count > 0 && line.Facts.All(f => f.Kind == FactKinds.Attaches);
                _factsBody.AddChild(attachmentsCount && !_attachmentsOn ? CountWithShowOnBone(line, "CollectionLine" + lineNumber++) : FactsLine(line, "CollectionLine" + lineNumber++, writing && group.Kind.Length > 0));
            }
            // A landmark's ATTACHES HERE: Show them on the bone under its lines, while they are off (S7-facts).
            if (group.Kind == FactKinds.Attaches && sheet.ForMark && !_attachmentsOn) _factsBody.AddChild(ShowOnBoneLink("ShowAttachmentsHere"));
        }
        if (sheet.Sources.Length > 0) _factsBody.AddChild(FactsSources(sheet.Sources));
        if (writing)
        {
            // + Add a fact to the collection…, and the note under it (S7-write).
            Button addToCollection = LinkButton("+ Add a fact to the collection…", AddToCollectionWords(sheet), () => OpenFactWindow(null, aboutTheBone: false, collection: true));
            addToCollection.Name = "AddCollectionFact";
            Bones.Ui.Look.FontSize(addToCollection, 13);
            addToCollection.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            _factsBody.AddChild(addToCollection);
            _factsBody.AddChild(FactsText("Written into the pack's facts file; everyone with the collection sees them. A right-click on a fact: Change…, Remove, Checked by an anatomist…", 11, Bones.Ui.Look.Quiet, "WritingNote"));
        }

        // ---- Yours.
        _factsBody.AddChild(FactsHeading("YOURS", 11, Bones.Ui.Look.Dim, "Yours", 10));
        if (sheet.Yours.Count == 0) _factsBody.AddChild(FactsText("None yet.", 12, Bones.Ui.Look.Quiet, "YoursNone"));
        int ownNumber = 0;
        foreach (Fact fact in sheet.Yours) _factsBody.AddChild(OwnFactRow(fact, "Own" + ownNumber++));
        Button add = LinkButton("+ Add a fact…", AddWords(sheet), () => OpenFactWindow(null, aboutTheBone: false));
        add.Name = "AddOwnFact";
        Bones.Ui.Look.FontSize(add, 13);
        add.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _factsBody.AddChild(add);

        // ---- Test me on this landmark (a landmark chosen), and Learn this bone: a walk round the scan's marked landmarks, each step with its note and facts.
        HFlowContainer buttons = new() { Name = "FactsButtons" };
        buttons.AddThemeConstantOverride("h_separation", 8);
        buttons.AddThemeConstantOverride("v_separation", 6);
        if (sheet.Landmark is { } testing && mark != null)
        {
            bool can = LandmarkTest.CanTest(LandmarkTest.Marks(_pack, model.Bone, _modelPanel.AllAnnotations(), testing.Id));
            Button test = new() { Name = "FactsTestMe", Text = LandmarkTest.ButtonText, FocusMode = Control.FocusModeEnum.None, Disabled = !can,
                TooltipText = Bones.Ui.Tips.Text(LandmarkTest.Tip(sheet.Title, can)) };
            Bones.Ui.Look.FontSize(test, 13);
            test.Pressed += TestLandmark;
            buttons.AddChild(test);
        }
        Button learn = new() { Name = "FactsLearn", Text = "Learn this bone", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("A walk round this scan's marked landmarks, one at a time, each named, with its note (the Study panel's Learn this bone)") };
        Bones.Ui.Look.FontSize(learn, 13);
        learn.Pressed += StartLearn;
        buttons.AddChild(learn);
        _factsBody.AddChild(buttons);
    }

    /// <summary>The line under the collection's facts: their sources wrapping across the part, Sources… under them.</summary>
    private Control FactsSources(string sourcesLine)
    {
        VBoxContainer sources = new() { Name = "FactsSources" };
        sources.AddThemeConstantOverride("separation", 0);
        Label words = FactsText(sourcesLine + " ·", 11, Bones.Ui.Look.Dim, "SourcesWords");
        words.CustomMinimumSize = new Vector2(0f, 0f);
        sources.AddChild(words);
        Button more = LinkButton("Sources…", "Every source the collection's facts cite, and how many facts each gives", OpenFactSources);
        more.Name = "SourcesButton";
        more.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Bones.Ui.Look.FontSize(more, 11);
        sources.AddChild(more);
        return sources;
    }

    /// <summary>Show them on the bone: the model's menu › Mark › Show attachments, from Facts (S7-facts, S7-bone).</summary>
    private Button ShowOnBoneLink(string name)
    {
        Button show = LinkButton("Show them on the bone", "Draw the bone's attachments on it, origins red and insertions blue, named beside it; Facts then lists them (also the model's menu › Mark › Show attachments)", () => SetAttachments(true));
        show.Name = name;
        Bones.Ui.Look.FontSize(show, 13);
        show.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        return show;
    }

    /// <summary>ON THIS BONE's count of attachments, then "· Show them on the bone" on the same line where it fits (S7-bone).</summary>
    private Control CountWithShowOnBone(FactSheetLine line, string name)
    {
        HFlowContainer row = new() { Name = name };
        row.AddThemeConstantOverride("h_separation", 4);
        Label words = FactsText(line.Text + " ·", 13, Bones.Ui.Look.Text, "Words");
        words.AutowrapMode = TextServer.AutowrapMode.Off;
        words.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        words.MouseFilter = Control.MouseFilterEnum.Stop;
        words.TooltipText = Bones.Ui.Tips.Text(line.Tip.Length > 0 ? line.Tip : line.Text);
        row.AddChild(words);
        row.AddChild(ShowOnBoneLink("ShowAttachments"));
        return row;
    }

    private static string AddWords(FactSheet sheet) =>
        sheet.Landmark != null ? $"Add a fact of your own about the {sheet.Title.ToLowerInvariant()}: kept on this computer with your marks, never in the collection"
        : sheet.ForMark ? "Add a fact of your own drawn on this painted area: kept on this computer with your marks, never in the collection"
        : "Add a fact of your own about the bone: kept on this computer with your marks, never in the collection";

    private static string AddToCollectionWords(FactSheet sheet) =>
        sheet.Landmark != null ? $"Add a fact about the {sheet.Title.ToLowerInvariant()} to the collection: written into the pack's facts file, with its source; everyone with the collection sees it"
        : "Add a fact about the bone to the collection: written into the pack's facts file, with its source; everyone with the collection sees it";

    private static Label FactsText(string text, int size, Color colour, string name)
    {
        Label label = new() { Name = name, Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        label.AddThemeColorOverride("font_color", colour);
        Bones.Ui.Look.FontSize(label, size);
        return label;
    }

    private static Label FactsHeading(string text, int size, Color colour, string name, int above)
    {
        Label label = FactsText(text, size, colour, name);
        Bones.Ui.Look.MakeStrong(label);
        label.CustomMinimumSize = new Vector2(0f, size + above + 4);
        label.VerticalAlignment = VerticalAlignment.Bottom;
        return label;
    }

    /// <summary>A line of the collection's: the small key of an attachment (origin red, insertion blue), the words, its source as the tip.</summary>
    private Control FactsLine(FactSheetLine line, string name, bool writing = false)
    {
        HBoxContainer row = new() { Name = name, MouseFilter = Control.MouseFilterEnum.Pass };
        row.AddThemeConstantOverride("separation", 7);
        if (line.Role.Length > 0)
        {
            ColorRect key = new()
            {
                Name = "Key",
                Color = line.Role == FactRoles.Origin ? OriginColour : InsertionColour,
                CustomMinimumSize = new Vector2(11f, 11f),
                SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            MarginContainer keyRoom = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
            keyRoom.AddThemeConstantOverride("margin_top", 4);
            keyRoom.AddChild(key);
            row.AddChild(keyRoom);
        }
        Label words = FactsText(line.Text, 13, Bones.Ui.Look.Text, "Words");
        words.MouseFilter = Control.MouseFilterEnum.Stop;
        words.TooltipText = Bones.Ui.Tips.Text(line.Tip.Length > 0 ? line.Tip : line.Text);
        row.AddChild(words);
        if (writing && line.Facts.Count > 0)
        {
            // In author mode: Change… after a fact, and a right-click: Change…, Remove, Checked by an anatomist… (S7-write).
            List<Fact> facts = line.Facts;
            void RightClick(InputEvent e)
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) OpenCollectionFactMenu(facts, GetViewport().GetMousePosition());
            }
            row.GuiInput += RightClick;
            words.GuiInput += RightClick;
            if (facts.Count == 1)
            {
                words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                Button change = LinkButton("Change…", "Change this fact of the collection's, or remove it (a right-click on it also offers Checked by an anatomist…)", () => OpenFactWindow(facts[0], aboutTheBone: false, collection: true));
                change.Name = "Change";
                change.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
                Bones.Ui.Look.FontSize(change, 11);
                row.AddChild(change);
            }
        }
        return row;
    }

    /// <summary>One of the person's own facts: its words in a block edged blue, and under it its kind, whether it is asked in sessions, and Change….</summary>
    private Control OwnFactRow(Fact fact, string name)
    {
        PanelContainer block = new() { Name = name };
        StyleBoxFlat look = Bones.Ui.Look.Box(YoursBacking, 0, 0);
        look.BorderWidthLeft = 2;
        look.BorderColor = YoursEdge;
        look.CornerRadiusTopRight = look.CornerRadiusBottomRight = 4;
        look.ContentMarginLeft = 8;
        look.ContentMarginRight = 8;
        look.ContentMarginTop = 4;
        look.ContentMarginBottom = 4;
        block.AddThemeStyleboxOverride("panel", look);
        VBoxContainer inside = new();
        inside.AddThemeConstantOverride("separation", 1);
        string words = FactLookup.Line(_pack!, fact);
        if (FactKinds.IsText(fact.Kind)) words = "“" + words + "”";
        Label text = FactsText(words, 13, Bones.Ui.Look.Text, "Words");
        text.MouseFilter = Control.MouseFilterEnum.Stop;
        text.TooltipText = Bones.Ui.Tips.Text(fact.Source.Trim().Length > 0 ? "Your own fact, from " + fact.Source.Trim() : "Your own fact");
        inside.AddChild(text);
        HBoxContainer under = new() { Name = "Under" };
        under.AddThemeConstantOverride("separation", 4);
        Label about = FactsText(OwnKindWords(fact.Kind) + " · " + (fact.Ask ? "asked in sessions" : "not asked in sessions") + " ·", 11, Bones.Ui.Look.Quiet, "About");
        about.AutowrapMode = TextServer.AutowrapMode.Off;
        about.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        under.AddChild(about);
        Button change = LinkButton("Change…", "Change this fact of your own, or remove it", () => OpenFactWindow(fact, aboutTheBone: false));
        change.Name = "Change";
        Bones.Ui.Look.FontSize(change, 11);
        under.AddChild(change);
        inside.AddChild(under);
        block.AddChild(inside);
        return block;
    }

    /// <summary>A kind of fact as one's own is described under it: "a note of my own", "attaches here".</summary>
    private static string OwnKindWords(string kind) => kind == FactKinds.Note ? "a note of my own" : FactKinds.Heading(kind).ToLowerInvariant();

    // ---- The facts' menu ----------------------------------------------------------------

    private void OpenFactsMenu(Control from)
    {
        if (_factsMenu != null && IsInstanceValid(_factsMenu)) _factsMenu.QueueFree();
        PopupMenu menu = new() { Name = "FactsMenu" };
        AddChild(menu);
        menu.PopupHide += () => Callable.From(() => { if (IsInstanceValid(menu)) menu.QueueFree(); }).CallDeferred();
        _factsMenu = menu;
        bool scan = _modelPanel.Model != null && _factsSheet != null;
        if (IsAuthoring() && scan)
        {
            // In author mode (S7-write): a fact about the bone (with a mark chosen), a fact to the collection, one of my own; then the sources.
            if (_factsSheet is { ForMark: true })
            {
                menu.AddItem("Add a fact about the bone…", FactsMenuAddCollectionBone);
                Bones.Ui.Tips.Line(menu, FactsMenuAddCollectionBone, "Add a fact about the whole bone to the collection (what kind of bone, what it meets, what passes along it, if it breaks, how it grows): written into the pack's facts file, with its source");
            }
            menu.AddItem("Add a fact to the collection…", FactsMenuAddCollection);
            Bones.Ui.Tips.Line(menu, FactsMenuAddCollection, AddToCollectionWords(_factsSheet!));
            menu.AddItem("Add a fact of my own…", FactsMenuAddOwn);
            Bones.Ui.Tips.Line(menu, FactsMenuAddOwn, AddWords(_factsSheet!));
            menu.AddSeparator();
            menu.AddItem("Sources of the facts…", FactsMenuSources);
            Bones.Ui.Tips.Line(menu, FactsMenuSources, "Every source the collection's facts cite, and how many facts each gives");
            menu.IdPressed += chosen =>
            {
                if (chosen == FactsMenuAddCollectionBone) OpenFactWindow(null, aboutTheBone: true, collection: true);
                else if (chosen == FactsMenuAddCollection) OpenFactWindow(null, aboutTheBone: false, collection: true);
                else if (chosen == FactsMenuAddOwn) OpenFactWindow(null, aboutTheBone: false);
                else if (chosen == FactsMenuSources) OpenFactSources();
            };
            Rect2 near = from.GetGlobalRect();
            menu.Popup(new Rect2I((Vector2I)(near.Position + new Vector2(0f, near.Size.Y + 2f)), Vector2I.Zero));
            return;
        }
        string about = _factsSheet?.Landmark != null ? "Add a fact of my own about the " + _factsSheet.Title.ToLowerInvariant() + "…" : "Add a fact of my own…";
        menu.AddItem(about, FactsMenuAddOwn);
        Bones.Ui.Tips.Line(menu, FactsMenuAddOwn, scan ? AddWords(_factsSheet!) : "Show a scan first");
        menu.SetItemDisabled(menu.GetItemIndex(FactsMenuAddOwn), !scan);
        if (_factsSheet is { ForMark: true })
        {
            menu.AddItem("Add a fact of my own about the bone…", FactsMenuAddOwnBone);
            Bones.Ui.Tips.Line(menu, FactsMenuAddOwnBone, "Add a fact of your own about the whole bone (what kind of bone, how it grows, a note): kept on this computer with your marks");
        }
        menu.AddSeparator();
        menu.AddItem("Sources of the facts…", FactsMenuSources);
        Bones.Ui.Tips.Line(menu, FactsMenuSources, "Every source the collection's facts cite, and how many facts each gives");
        menu.IdPressed += chosen =>
        {
            if (chosen == FactsMenuAddOwn) OpenFactWindow(null, aboutTheBone: false);
            else if (chosen == FactsMenuAddOwnBone) OpenFactWindow(null, aboutTheBone: true);
            else if (chosen == FactsMenuSources) OpenFactSources();
        };
        Rect2 at = from.GetGlobalRect();
        menu.Popup(new Rect2I((Vector2I)(at.Position + new Vector2(0f, at.Size.Y + 2f)), Vector2I.Zero));
    }

    // ---- One of the collection's facts, in author mode (S7-write) ------------------------------

    /// <summary>A right-click on one of the collection's facts: Change…, Remove, Checked by an anatomist…; a line standing for several facts names each.</summary>
    private void OpenCollectionFactMenu(List<Fact> facts, Vector2 at)
    {
        if (!IsAuthoring() || _pack == null || facts.Count == 0) return;
        if (_factLineMenu != null && IsInstanceValid(_factLineMenu)) _factLineMenu.QueueFree();
        PopupMenu menu = new() { Name = "FactLineMenu" };
        AddChild(menu);
        menu.PopupHide += () => Callable.From(() => { if (IsInstanceValid(menu)) menu.QueueFree(); }).CallDeferred();
        _factLineMenu = menu;
        for (int i = 0; i < facts.Count; i++)
        {
            if (facts.Count > 1)
            {
                if (i > 0) menu.AddSeparator();
                menu.AddItem(FactLookup.Line(_pack, facts[i]), 1000 + i);
                menu.SetItemDisabled(menu.GetItemIndex(1000 + i), true);
            }
            menu.AddItem("Change…", i * 10 + FactMenuChange);
            Bones.Ui.Tips.Line(menu, i * 10 + FactMenuChange, "Change this fact of the collection's in its place: what it says, where it is drawn, its source");
            menu.AddItem("Remove", i * 10 + FactMenuRemove);
            Bones.Ui.Tips.Line(menu, i * 10 + FactMenuRemove, "Take this fact out of the pack's facts file (asked once)");
            menu.AddItem("Checked by an anatomist…", i * 10 + FactMenuChecked);
            Bones.Ui.Tips.Line(menu, i * 10 + FactMenuChecked, "Say which anatomist checked this fact, and when: kept with it in the pack");
        }
        menu.IdPressed += chosen =>
        {
            if (chosen >= 1000 || chosen / 10 >= facts.Count) return;
            Fact fact = facts[(int)chosen / 10];
            switch ((int)chosen % 10)
            {
                case FactMenuChange: OpenFactWindow(fact, aboutTheBone: false, collection: true); break;
                case FactMenuRemove: AskRemoveCollectionFact(fact); break;
                case FactMenuChecked:
                    OpenFactWindow(fact, aboutTheBone: false, collection: true);
                    _factCheckedBy.CallDeferred(Control.MethodName.GrabFocus);
                    break;
            }
        };
        menu.Popup(new Rect2I((Vector2I)at, Vector2I.Zero));
    }

    /// <summary>Ask once before one of the collection's facts is taken out of the pack's file.</summary>
    private void AskRemoveCollectionFact(Fact fact)
    {
        if (_pack == null) return;
        if (_factRemoveAsk == null || !IsInstanceValid(_factRemoveAsk))
        {
            _factRemoveAsk = new ConfirmationDialog { Name = "RemoveCollectionFact", Title = "Remove from the collection", OkButtonText = "Remove", Exclusive = false, Transient = true };
            _factRemoveAsk.Confirmed += () => RemoveCollectionFact(_factRemoveId);
            AddChild(_factRemoveAsk);
        }
        _factRemoveId = fact.Id;
        _factRemoveAsk.DialogText = "Remove this fact from the collection?\n\n" + FactLookup.Line(_pack, fact)
            + "\n\nIt is taken out of the pack's facts file: everyone with the collection loses it.";
        _factRemoveAsk.PopupCentered(new Vector2I(520, 200));
    }

    /// <summary>Take one of the collection's facts out of the pack's file. Returns "" when done, else what is wrong (also said).</summary>
    private string RemoveCollectionFact(string id)
    {
        if (_pack == null) return "No scan is on show.";
        string problem = FactWriting.Remove(_pack, CollectionFactsFile(), id);
        if (problem.Length > 0) SayFactProblem(problem);
        else _factWindow.Hide();
        StudyScansChanged();
        RefreshFacts();
        return problem;
    }

    /// <summary>What went wrong in writing the collection's facts: in the window when it is open, else in a small window of its own.</summary>
    private void SayFactProblem(string problem)
    {
        if (_factWindow.Visible)
        {
            _factProblem.Text = problem;
            _factProblem.Visible = true;
            return;
        }
        AcceptDialog said = new() { Name = "FactProblem", Title = "The collection's facts", DialogText = problem, OkButtonText = "Close", Exclusive = false, Transient = true };
        said.Confirmed += said.QueueFree;
        said.Canceled += said.QueueFree;
        AddChild(said);
        said.PopupCentered(new Vector2I(520, 160));
    }

    /// <summary>A scan's features for the facts' checks: the live ones for the scan on show, else its settings file's.</summary>
    private IReadOnlyList<Annotation> FeaturesForFactCheck(Specimen scan) =>
        _modelPanel.Model?.Specimen.Id == scan.Id ? _modelPanel.AllAnnotations().ToList() : FactCheck.FeaturesOf(_pack!, scan);

    // ---- Sources of the facts -------------------------------------------------------------

    private AcceptDialog? _factSources;

    /// <summary>Every source the collection's facts cite, with how many facts each gives and how many an anatomist has checked.</summary>
    private void OpenFactSources()
    {
        if (_pack == null) return;
        if (_factSources == null || !IsInstanceValid(_factSources))
        {
            _factSources = new AcceptDialog { Name = "FactSources", Title = "Sources of the facts", OkButtonText = "Close", Exclusive = false, Transient = true };
            AddChild(_factSources);
        }
        _factSources.DialogText = FactSourcesText(_pack);
        _factSources.PopupCentered(new Vector2I(560, 260));
    }

    /// <summary>The sources' window's words.</summary>
    private static string FactSourcesText(ContentPack pack)
    {
        if (pack.Facts.Count == 0) return "The collection has no facts yet. The team writes them in author mode, each with its source; they are listed here as they come.";
        List<string> lines = new() { $"The collection's {pack.Facts.Count} facts cite:" };
        foreach (IGrouping<string, Fact> source in pack.Facts.GroupBy(f => f.Source.Trim().Length > 0 ? f.Source.Trim() : "No source given").OrderByDescending(g => g.Count()))
        {
            int checkedCount = source.Count(f => f.CheckedBy.Trim().Length > 0);
            lines.Add($"• {source.Key}: {source.Count()} {(source.Count() == 1 ? "fact" : "facts")}, {(checkedCount == 0 ? "none" : checkedCount.ToString())} checked by an anatomist");
        }
        return string.Join("\n", lines);
    }

    // ---- The window Add a fact (one's own) ---------------------------------------------------

    private Window _factWindow = null!;
    private Label _factWindowAbout = null!, _factWhatLabel = null!, _factTextLabel = null!, _factProblem = null!, _factJointLabel = null!;
    private VBoxContainer _factKinds = null!;
    private readonly List<(string Kind, CheckBox Box)> _factKindBoxes = new();
    private LineEdit _factWhat = null!, _factJoint = null!, _factSource = null!;
    private OptionButton _factRole = null!;
    private HFlowContainer _factOffered = null!;
    private TextEdit _factText = null!;
    private CheckBox _factAsk = null!;
    private Button _factSave = null!, _factRemove = null!;
    private HBoxContainer _factWhatRow = null!;
    /// <summary>The fact being changed (null when adding one), and what the new one is about: its bone, landmark, and a painted area's scan and feature.</summary>
    private Fact? _factChanging;
    private Bone? _factBone;
    private Landmark? _factLandmark;
    private string _factScan = "", _factFeature = "";
    private string _factKind = FactKinds.Attaches;
    /// <summary>The window writes one of the collection's facts (author mode, S7-write), not one's own.</summary>
    private bool _factForCollection;
    private LineEdit _factWhere = null!, _factCheckedBy = null!, _factCheckedOn = null!;
    private Label _factDrawnLabel = null!, _factSourceLabel = null!, _factCheckedLabel = null!, _factKeptWhere = null!, _factPaintedNone = null!;
    private VBoxContainer _factDrawn = null!;
    private HBoxContainer _factCheckedRow = null!;
    private readonly List<(string Drawn, CheckBox Box)> _factDrawnBoxes = new();
    private OptionButton _factPainted = null!;
    /// <summary>The painted areas offered for a fact of the collection's drawn on paint: scan and feature.</summary>
    private readonly List<(string Scan, string Feature)> _factPaintedChoices = new();
    private string _factDrawnChoice = FactDrawing.None;

    private void BuildFactWindow()
    {
        _factWindow = new Window
        {
            Name = "FactWindow",
            Title = "Add a fact",
            Size = new Vector2I(500, 640),
            MinSize = new Vector2I(420, 520),
            Exclusive = true,
            Transient = true,
            Visible = false,
            WrapControls = false,
        };
        _factWindow.CloseRequested += _factWindow.Hide;
        AddChild(_factWindow);
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _factWindow.AddChild(backing);
        ScrollContainer scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _factWindow.AddChild(scroll);
        VBoxContainer column = new() { Name = "Column", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 6);
        MarginContainer padded = Bones.Library.Ui.Padded(column, 14);
        padded.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(padded);

        _factWindowAbout = FactsText("", 12, Bones.Ui.Look.Quiet, "FactAbout");
        column.AddChild(_factWindowAbout);
        column.AddChild(FactsHeading("WHAT KIND", 10, Bones.Ui.Look.Quiet, "KindHeading", 6));
        _factKinds = new VBoxContainer { Name = "Kinds" };
        _factKinds.AddThemeConstantOverride("separation", 0);
        column.AddChild(_factKinds);
        ButtonGroup kinds = new();
        foreach ((string kind, string words, string more) in new[]
        {
            (FactKinds.Attaches, "Attaches here", "a muscle or ligament"),
            (FactKinds.Passes, "Passes here", "a nerve, vessel or tendon"),
            (FactKinds.Meets, "Meets here", "a bone, at a joint"),
            (FactKinds.Felt, "Felt through the skin", ""),
            (FactKinds.Breaks, "If it breaks", "what is at risk"),
            (FactKinds.Grows, "How it grows", "its centres, when they appear and join"),
            (FactKinds.KindOfBone, "What kind of bone", "long, short, flat, irregular, sesamoid"),
            (FactKinds.Note, "A note of my own", ""),
        })
        {
            CheckBox box = new() { Name = "Kind_" + kind, Text = words + (more.Length > 0 ? "  ·  " + more : ""), ButtonGroup = kinds, FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text("The kind of fact: " + words.ToLowerInvariant() + (more.Length > 0 ? " (" + more + ")" : "")) };
            Bones.Ui.Look.FontSize(box, 13);
            GiveTickLook(box);
            string chosen = kind;
            box.Pressed += () => SetFactKind(chosen);
            _factKinds.AddChild(box);
            _factKindBoxes.Add((kind, box));
        }

        _factWhatLabel = FactsHeading("WHAT ATTACHES", 10, Bones.Ui.Look.Quiet, "WhatHeading", 8);
        column.AddChild(_factWhatLabel);
        _factWhatRow = new HBoxContainer { Name = "WhatRow" };
        _factWhatRow.AddThemeConstantOverride("separation", 8);
        _factWhat = new LineEdit { Name = "What", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MaxLength = 200,
            TooltipText = Bones.Ui.Tips.Text("What the fact names: the muscle or ligament, what passes, what is at risk, the bone met. Names already in the collection are offered as you type; any other is kept as typed") };
        Bones.Ui.Look.FontSize(_factWhat, 14);
        _factWhat.TextChanged += _ => OfferFactNames();
        _factWhat.TextSubmitted += _ => SaveFactWindow();
        _factWhatRow.AddChild(_factWhat);
        _factRole = new OptionButton { Name = "Role", CustomMinimumSize = new Vector2(130f, 0f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Whether the muscle begins here (its origin) or ends here (its insertion); not said for a ligament or a capsule") };
        _factRole.AddItem("Not said", 0);
        _factRole.AddItem("Origin", 1);
        _factRole.AddItem("Insertion", 2);
        Bones.Ui.Look.FontSize(_factRole, 13);
        _factWhatRow.AddChild(_factRole);
        column.AddChild(_factWhatRow);
        _factWhere = new LineEdit { Name = "Where", PlaceholderText = "where on it: its middle facet", MaxLength = 200, Visible = false,
            TooltipText = Bones.Ui.Tips.Text("Where on the landmark it attaches, in words (not needed)") };
        Bones.Ui.Look.FontSize(_factWhere, 14);
        column.AddChild(_factWhere);
        _factOffered = new HFlowContainer { Name = "Offered" };
        _factOffered.AddThemeConstantOverride("h_separation", 8);
        column.AddChild(_factOffered);
        _factJointLabel = FactsHeading("AT WHICH JOINT (NOT NEEDED)", 10, Bones.Ui.Look.Quiet, "JointHeading", 6);
        column.AddChild(_factJointLabel);
        _factJoint = new LineEdit { Name = "Joint", PlaceholderText = "glenohumeral joint", MaxLength = 200, TooltipText = Bones.Ui.Tips.Text("The joint where the two bones meet, in words") };
        Bones.Ui.Look.FontSize(_factJoint, 14);
        column.AddChild(_factJoint);

        // Where it is drawn on the bone: the collection's only (S7-write).
        _factDrawnLabel = FactsHeading("WHERE IT IS DRAWN ON THE BONE", 10, Bones.Ui.Look.Quiet, "DrawnHeading", 8);
        column.AddChild(_factDrawnLabel);
        _factDrawn = new VBoxContainer { Name = "Drawn" };
        _factDrawn.AddThemeConstantOverride("separation", 0);
        column.AddChild(_factDrawn);
        ButtonGroup drawn = new();
        foreach ((string way, string words, string tip) in new[]
        {
            (FactDrawing.OnLandmark, "On this landmark's marked area, wherever it is marked", "Drawn on the landmark's marked area on every scan where it is marked"),
            (FactDrawing.Painted, "On an area painted on this scan…  ·  the paint brush", "Drawn on an area painted on this scan with the paint brush (the model's menu › Mark): choose the area below"),
            (FactDrawing.None, "Not drawn: listed only", "Listed in Facts and asked, but not drawn on the bone"),
        })
        {
            CheckBox box = new() { Name = "Drawn_" + (way.Length > 0 ? way : "none"), Text = words, ButtonGroup = drawn, FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text(tip) };
            Bones.Ui.Look.FontSize(box, 13);
            GiveTickLook(box);
            string chosen = way;
            box.Pressed += () => SetFactDrawn(chosen);
            _factDrawn.AddChild(box);
            _factDrawnBoxes.Add((way, box));
        }
        _factPainted = new OptionButton { Name = "Painted", FocusMode = Control.FocusModeEnum.None, TooltipText = Bones.Ui.Tips.Text("The area painted on this scan that the fact is drawn on") };
        Bones.Ui.Look.FontSize(_factPainted, 13);
        _factDrawn.AddChild(_factPainted);
        _factPaintedNone = FactsText("No area is painted on this scan yet: paint one with the paint brush (the model's menu › Mark), then choose it here.", 12, Bones.Ui.Look.Hint, "PaintedNone");
        _factDrawn.AddChild(_factPaintedNone);

        _factTextLabel = FactsHeading("IN MY WORDS (NOT NEEDED)", 10, Bones.Ui.Look.Quiet, "TextHeading", 8);
        column.AddChild(_factTextLabel);
        _factText = new TextEdit { Name = "Text", WrapMode = TextEdit.LineWrappingMode.Boundary, CustomMinimumSize = new Vector2(0f, 64f),
            TooltipText = Bones.Ui.Tips.Text("The fact in your own words: the whole of a note, what is felt through the skin or how it grows; for the other kinds, more about it") };
        Bones.Ui.Look.FontSize(_factText, 14);
        column.AddChild(_factText);

        _factSourceLabel = FactsHeading("WHERE IT CAME FROM (NOT NEEDED)", 10, Bones.Ui.Look.Quiet, "SourceHeading", 8);
        column.AddChild(_factSourceLabel);
        _factSource = new LineEdit { Name = "Source", PlaceholderText = "Lecture 4, slide 12", MaxLength = 300, TooltipText = Bones.Ui.Tips.Text("Where you learnt it: a book, a lecture, a slide (not needed for your own facts)") };
        Bones.Ui.Look.FontSize(_factSource, 14);
        _factSource.TextSubmitted += _ => SaveFactWindow();
        column.AddChild(_factSource);
        // Checked by an anatomist: the collection's only, not needed but encouraged (S7-write, D-141).
        _factCheckedLabel = FactsHeading("CHECKED BY AN ANATOMIST (NOT NEEDED; ENCOURAGED)", 10, Bones.Ui.Look.Quiet, "CheckedHeading", 8);
        column.AddChild(_factCheckedLabel);
        _factCheckedRow = new HBoxContainer { Name = "CheckedRow" };
        _factCheckedRow.AddThemeConstantOverride("separation", 8);
        _factCheckedBy = new LineEdit { Name = "CheckedBy", PlaceholderText = "their name", MaxLength = 200, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = Bones.Ui.Tips.Text("The anatomist who checked this fact (not needed; encouraged)") };
        Bones.Ui.Look.FontSize(_factCheckedBy, 14);
        _factCheckedBy.TextSubmitted += _ => SaveFactWindow();
        _factCheckedRow.AddChild(_factCheckedBy);
        _factCheckedOn = new LineEdit { Name = "CheckedOn", PlaceholderText = "the date", MaxLength = 10, CustomMinimumSize = new Vector2(120f, 0f),
            TooltipText = Bones.Ui.Tips.Text("The day they checked it, as year-month-day (2026-12-09); today when a name is given and this is left empty") };
        Bones.Ui.Look.FontSize(_factCheckedOn, 14);
        _factCheckedOn.TextSubmitted += _ => SaveFactWindow();
        _factCheckedRow.AddChild(_factCheckedOn);
        column.AddChild(_factCheckedRow);
        _factAsk = new CheckBox { Name = "Ask", Text = "Ask me about it in sessions", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Sessions that take your own facts ask about it (the planner's Beyond names, Facts from: My own or Both)") };
        Bones.Ui.Look.FontSize(_factAsk, 13);
        GiveTickLook(_factAsk);
        column.AddChild(_factAsk);
        _factProblem = FactsText("", 13, Bones.Ui.Look.Warning, "Problem");
        _factProblem.Visible = false;
        column.AddChild(_factProblem);

        HBoxContainer buttons = new() { Name = "Buttons" };
        buttons.AddThemeConstantOverride("separation", 10);
        _factRemove = Bones.Library.Ui.Button("Remove", "Remove this fact of your own", RemoveFactInWindow, 100f);
        _factRemove.Name = "Remove";
        buttons.AddChild(_factRemove);
        buttons.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        Button cancel = Bones.Library.Ui.Button("Cancel", "Close this window without keeping anything", _factWindow.Hide, 100f);
        cancel.Name = "Cancel";
        buttons.AddChild(cancel);
        _factSave = Bones.Library.Ui.Button("Add", "Keep the fact, on this computer with your marks", () => SaveFactWindow(), 120f);
        _factSave.Name = "Save";
        buttons.AddChild(_factSave);
        column.AddChild(buttons);
        _factKeptWhere = FactsText("Kept with your marks and notes, never in the collection. Save a copy with features… carries it.", 12, Bones.Ui.Look.Quiet, "KeptWhere");
        column.AddChild(_factKeptWhere);
    }

    /// <summary>
    /// Open the window to add a fact of one's own about what Facts shows (the
    /// landmark, a painted area, or the bone; the bone when
    /// <paramref name="aboutTheBone"/>), or to change one. With
    /// <paramref name="collection"/>, one of the collection's, in author mode
    /// (S7-write): written into the pack's facts file, with where it is
    /// drawn, its source (needed) and the anatomist who checked it.
    /// </summary>
    private void OpenFactWindow(Fact? changing, bool aboutTheBone, bool collection = false)
    {
        if (_pack == null || _modelPanel.Model is not { } model) return;
        if (collection && !IsAuthoring()) return;
        _factForCollection = collection;
        _factChanging = changing;
        _factBone = model.Bone;
        _factLandmark = null;
        _factScan = _factFeature = "";
        string subject, named;
        if (changing != null)
        {
            _factLandmark = changing.Landmark.Length > 0 ? _pack.LandmarkById(changing.Landmark) : null;
            _factScan = changing.Scan;
            _factFeature = changing.Feature;
            named = FactLookup.BoneNameOfStem(_pack, changing.Bone);
            subject = _factLandmark != null ? _factLandmark.En : Bones.Core.Study.StudyNames.InSentence(named);
            if (_factLandmark != null) named = _factLandmark.En;
        }
        else if (!aboutTheBone && _factsSheet?.Landmark is { } landmark)
        {
            _factLandmark = landmark;
            subject = named = landmark.En;
        }
        else if (!aboutTheBone && _factsSheet is { ForMark: true } && ChosenMark() is { } area)
        {
            _factScan = model.Specimen.Id;
            _factFeature = area.Id;
            subject = named = area.Name.Trim().Length > 0 ? area.Name.Trim() : "the area chosen";
        }
        else
        {
            named = FactLookup.BoneNameOfStem(_pack, ContentPack.StemOf(model.Bone));
            subject = Bones.Core.Study.StudyNames.WithThe(named);
        }
        _factWindow.Title = collection ? (changing != null ? "Change a fact of the collection: " : "Add a fact to the collection: ") + named
            : (changing != null ? "Change a fact about " : "Add a fact about ") + subject;
        string stem = changing?.Bone ?? ContentPack.StemOf(model.Bone);
        _factWindowAbout.Text = collection
            ? Bones.Core.Study.StudyNames.InSentence(FactLookup.BoneNameOfStem(_pack, stem)) + " · the collection's, written into the pack · left and right share it"
            : Bones.Core.Study.StudyNames.InSentence(FactLookup.BoneNameOfStem(_pack, stem)) + " · yours, kept on this computer · left and right share it"
                + (_factFeature.Length > 0 ? " · drawn on this painted area of this scan" : "");
        // A landmark's kinds; the bone's add what kind of bone and how it grows.
        bool whole = _factLandmark == null && (_factFeature.Length == 0 || collection);
        foreach ((string kind, CheckBox box) in _factKindBoxes)
        {
            box.Visible = whole || (kind != FactKinds.Grows && kind != FactKinds.KindOfBone);
            if (kind == FactKinds.Note) box.Text = collection ? "A note" : "A note of my own";
        }
        Fact start = changing ?? new Fact { Kind = whole ? FactKinds.KindOfBone : FactKinds.Attaches, Ask = true };
        _factWhat.Text = start.Kind == FactKinds.Meets ? (start.Meets.Length > 0 ? FactLookup.BoneNameOfStem(_pack, start.Meets) : "") : start.What;
        _factRole.Selected = start.Role == FactRoles.Origin ? 1 : start.Role == FactRoles.Insertion ? 2 : 0;
        _factJoint.Text = start.Joint;
        _factText.Text = start.Text;
        _factSource.Text = start.Source;
        _factAsk.ButtonPressed = start.Ask;
        _factWhere.Text = start.Where;
        _factCheckedBy.Text = start.CheckedBy;
        _factCheckedOn.Text = start.CheckedOn;
        // The collection's: where it is drawn, its source needed, who checked it; not asked about, not one's own.
        _factAsk.Visible = !collection;
        _factDrawnLabel.Visible = _factDrawn.Visible = collection;
        _factCheckedLabel.Visible = _factCheckedRow.Visible = collection;
        _factSourceLabel.Text = collection ? "WHERE IT CAME FROM (NEEDED)" : "WHERE IT CAME FROM (NOT NEEDED)";
        _factSource.PlaceholderText = collection ? "Gray's Anatomy (1918), the humerus" : "Lecture 4, slide 12";
        _factKeptWhere.Text = collection ? "Written into the pack's facts file; everyone with the collection sees it." : "Kept with your marks and notes, never in the collection. Save a copy with features… carries it.";
        if (collection) FillPaintedChoices(model, changing);
        string drawnStart = changing != null ? changing.Drawn : _factFeature.Length > 0 ? FactDrawing.Painted : _factLandmark != null ? FactDrawing.OnLandmark : FactDrawing.None;
        _factDrawnBoxes.Single(b => b.Drawn == FactDrawing.OnLandmark).Box.Visible = _factLandmark != null;
        SetFactDrawn(drawnStart == FactDrawing.OnLandmark && _factLandmark == null ? FactDrawing.None : drawnStart);
        _factProblem.Visible = false;
        _factRemove.Visible = changing != null;
        _factRemove.TooltipText = Bones.Ui.Tips.Text(collection ? "Take this fact out of the pack's facts file (asked once)" : "Remove this fact of your own");
        _factSave.Text = changing != null ? "Keep the change" : collection ? "Add to the collection" : "Add";
        _factSave.TooltipText = Bones.Ui.Tips.Text(collection ? "Write the fact into the pack's facts file: everyone with the collection sees it" : "Keep the fact, on this computer with your marks");
        _factSave.CustomMinimumSize = new Vector2(collection && changing == null ? 180f : 120f, _factSave.CustomMinimumSize.Y);
        SetFactKind(start.Kind);
        _factWindow.PopupCentered();
        _factWhat.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>The areas painted on the scan on show, offered for a fact of the collection's drawn on paint (and the area a fact being changed is drawn on, when on another scan).</summary>
    private void FillPaintedChoices(Bones.Model.ModelContext model, Fact? changing)
    {
        _factPainted.Clear();
        _factPaintedChoices.Clear();
        if (_pack != null && !_pack.IsOwn(model.Specimen))
        {
            int n = 0;
            foreach (Annotation painted in _modelPanel.AllAnnotations().Where(a => a.Kind == AnnotationKind.Brush))
            {
                n++;
                _factPainted.AddItem(painted.Name.Trim().Length > 0 ? painted.Name.Trim() : "Painted area " + n);
                _factPaintedChoices.Add((model.Specimen.Id, painted.Id));
            }
        }
        if (changing is { Drawn: FactDrawing.Painted } && !_factPaintedChoices.Contains((changing.Scan, changing.Feature)))
        {
            _factPainted.AddItem($"Painted feature {changing.Feature} of scan {changing.Scan}");
            _factPaintedChoices.Add((changing.Scan, changing.Feature));
        }
        int at = _factPaintedChoices.IndexOf((_factScan, _factFeature));
        if (at >= 0) _factPainted.Selected = at;
        else if (_factPaintedChoices.Count > 0) _factPainted.Selected = 0;
    }

    /// <summary>How a fact of the collection's is drawn on the bone: on its landmark, on a painted area (chosen below), or not drawn.</summary>
    private void SetFactDrawn(string way)
    {
        _factDrawnChoice = way;
        foreach ((string w, CheckBox box) in _factDrawnBoxes) box.SetPressedNoSignal(w == way);
        bool painted = way == FactDrawing.Painted;
        _factPainted.Visible = painted && _factPaintedChoices.Count > 0;
        _factPaintedNone.Visible = painted && _factPaintedChoices.Count == 0;
    }

    /// <summary>Show the fields a kind of fact needs: what it names (with origin or insertion for an attachment), the bone met and the joint, or its words.</summary>
    private void SetFactKind(string kind)
    {
        _factKind = kind;
        foreach ((string k, CheckBox box) in _factKindBoxes) box.SetPressedNoSignal(k == kind);
        bool names = FactKinds.NamesWhat(kind) || kind == FactKinds.Meets;
        _factWhatLabel.Visible = _factWhatRow.Visible = names;
        _factWhatLabel.Text = kind switch
        {
            FactKinds.Attaches => "WHAT ATTACHES",
            FactKinds.Passes => "WHAT PASSES",
            FactKinds.Breaks => "WHAT IS AT RISK",
            FactKinds.KindOfBone => "WHAT KIND OF BONE",
            FactKinds.Meets => "THE BONE IT MEETS",
            _ => "",
        };
        _factWhat.PlaceholderText = kind switch
        {
            FactKinds.Attaches => "teres minor",
            FactKinds.Passes => "radial nerve",
            FactKinds.Breaks => "axillary nerve",
            FactKinds.KindOfBone => "long bone",
            FactKinds.Meets => "scapula",
            _ => "",
        };
        _factRole.Visible = kind == FactKinds.Attaches;
        _factJointLabel.Visible = _factJoint.Visible = kind == FactKinds.Meets;
        _factWhere.Visible = _factForCollection && kind == FactKinds.Attaches;
        bool text = FactKinds.IsText(kind);
        string wordsHeading = _factForCollection ? "IN WORDS" : "IN MY WORDS";
        _factTextLabel.Text = text ? wordsHeading : wordsHeading + " (NOT NEEDED)";
        OfferFactNames();
    }

    /// <summary>The names offered as one types: the collection's (and one's own) of the kind; the bones for meets; the five kinds of bone.</summary>
    private void OfferFactNames()
    {
        foreach (Node child in _factOffered.GetChildren())
        {
            _factOffered.RemoveChild(child);
            child.QueueFree();
        }
        if (_pack == null || !_factWhatRow.Visible) return;
        IEnumerable<string> names = _factKind switch
        {
            FactKinds.Meets => _pack.Bones.Select(ContentPack.StemOf).Distinct().Select(s => FactLookup.BoneNameOfStem(_pack, s)),
            FactKinds.KindOfBone => new[] { "Long bone", "Short bone", "Flat bone", "Irregular bone", "Sesamoid bone" },
            _ => _pack.Facts.Concat(_ownFacts.Facts).Where(f => f.Kind == _factKind).Select(f => f.What.Trim()),
        };
        string typed = _factWhat.Text.Trim();
        List<string> offered = names.Where(n => n.Length > 0 && (typed.Length == 0 ? _factKind == FactKinds.KindOfBone : n.Contains(typed, StringComparison.OrdinalIgnoreCase) && !n.Equals(typed, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(5).ToList();
        foreach (string name in offered)
        {
            string chosen = name;
            Button offer = LinkButton(name, "Take this name", () =>
            {
                _factWhat.Text = chosen;
                _factWhat.CaretColumn = chosen.Length;
                OfferFactNames();
            });
            offer.Name = "Offer";
            Bones.Ui.Look.FontSize(offer, 12);
            _factOffered.AddChild(offer);
        }
        _factOffered.Visible = offered.Count > 0;
    }

    /// <summary>The fact as typed in the window.</summary>
    private Fact FactInWindow()
    {
        string stem = _factChanging?.Bone ?? (_factBone != null ? ContentPack.StemOf(_factBone) : "");
        Fact fact = new()
        {
            Bone = stem,
            Landmark = _factLandmark?.Id ?? "",
            Kind = _factKind,
            Text = _factText.Text.Trim(),
            Source = _factSource.Text.Trim(),
            Ask = !_factForCollection && _factAsk.ButtonPressed,
            Own = !_factForCollection,
        };
        if (FactKinds.NamesWhat(_factKind)) fact.What = _factWhat.Text.Trim();
        if (_factKind == FactKinds.Attaches) fact.Role = _factRole.Selected switch { 1 => FactRoles.Origin, 2 => FactRoles.Insertion, _ => "" };
        if (_factForCollection)
        {
            // The collection's: where on it, who checked it, and where it is drawn as chosen.
            if (_factKind == FactKinds.Attaches) fact.Where = _factWhere.Text.Trim();
            fact.CheckedBy = _factCheckedBy.Text.Trim();
            fact.CheckedOn = FactWriting.CheckedOn(fact.CheckedBy, _factCheckedOn.Text, System.DateTime.Today);
            if (_factKind == FactKinds.Meets)
            {
                fact.Meets = BoneStemNamed(_factWhat.Text);
                fact.Joint = _factJoint.Text.Trim();
            }
            fact.Drawn = _factDrawnChoice;
            if (fact.Drawn == FactDrawing.Painted && _factPainted.Selected >= 0 && _factPainted.Selected < _factPaintedChoices.Count)
                (fact.Scan, fact.Feature) = _factPaintedChoices[_factPainted.Selected];
            return fact;
        }
        if (_factKind == FactKinds.Meets)
        {
            fact.Meets = BoneStemNamed(_factWhat.Text);
            fact.Joint = _factJoint.Text.Trim();
        }
        if (_factFeature.Length > 0)
        {
            fact.Drawn = FactDrawing.Painted;
            fact.Scan = _factScan;
            fact.Feature = _factFeature;
        }
        else if (fact.Landmark.Length > 0) fact.Drawn = FactDrawing.OnLandmark;
        return fact;
    }

    /// <summary>A bone named as typed, without its side: "Scapula", "scapula (left)", "scapula" → "scapula"; the words as typed, tidied, when no bone has that name.</summary>
    private string BoneStemNamed(string typed)
    {
        string wanted = typed.Trim();
        if (_pack == null || wanted.Length == 0) return "";
        foreach (Bone bone in _pack.Bones)
        {
            string stem = ContentPack.StemOf(bone);
            if (stem.Equals(wanted, StringComparison.OrdinalIgnoreCase) || FactLookup.BoneNameOfStem(_pack, stem).Equals(wanted, StringComparison.OrdinalIgnoreCase)
                || _pack.BoneName(bone).Equals(wanted, StringComparison.OrdinalIgnoreCase))
                return stem;
        }
        return wanted.ToLowerInvariant().Replace(' ', '_');
    }

    /// <summary>Keep the fact as typed: say what is wrong and stay open, or keep it with one's own and close. Returns the problem, or "".</summary>
    private string SaveFactWindow()
    {
        if (_pack == null) return "No scan is on show.";
        if (_factForCollection) return SaveCollectionFactWindow();
        Fact fact = FactInWindow();
        fact.Id = _factChanging?.Id ?? _ownFacts.NewId(fact);
        string problem = "";
        if (_factKind == FactKinds.Meets && _factWhat.Text.Trim().Length == 0) problem = "Say which bone it meets.";
        else if (FactKinds.IsText(_factKind) && fact.Text.Length == 0) problem = "Write it in your words.";
        else
        {
            // The core's checks, but for the id (one's own facts' ids are the app's) and a twin among the collection's (warnings are not shown).
            List<PackIssue> issues = FactCheck.Problems(_pack, fact, own: true);
            PackIssue? error = issues.FirstOrDefault(i => i.Severity == IssueSeverity.Error);
            if (error != null) problem = PlainProblem(error.Message);
        }
        _factProblem.Text = problem;
        _factProblem.Visible = problem.Length > 0;
        if (problem.Length > 0) return problem;
        if (_factChanging != null) _ownFacts.Change(_factChanging.Id, fact);
        else _ownFacts.Add(fact);
        SaveOwnFacts();
        _factWindow.Hide();
        RefreshFacts();
        return "";
    }

    /// <summary>A check's message as the window says it: "fact 'humerus.….' says something attaches but not what…" → "This fact says something attaches but not what…".</summary>
    private static string PlainProblem(string message)
    {
        string rest = message;
        if (rest.StartsWith("fact '"))
        {
            int end = rest.IndexOf("' ", 6, StringComparison.Ordinal);
            if (end > 0) rest = rest[(end + 2)..];
        }
        else if (rest.StartsWith("a fact ")) rest = rest[7..];
        return "This fact " + rest;
    }

    /// <summary>
    /// Write the collection's fact as typed into the pack's facts file
    /// (author mode, S7-write): read afresh, checked as the pack is, written,
    /// and shown. Says what is wrong and stays open, else closes. Returns
    /// the problem, or "".
    /// </summary>
    private string SaveCollectionFactWindow()
    {
        if (_pack == null) return "No scan is on show.";
        Fact fact = FactInWindow();
        string problem = "";
        if (!IsAuthoring()) problem = "The collection's facts are written in author mode only.";
        else if (_factKind == FactKinds.Meets && _factWhat.Text.Trim().Length == 0) problem = "Say which bone it meets.";
        else if (FactKinds.IsText(_factKind) && fact.Text.Length == 0) problem = "Write it in words.";
        else if (fact.Source.Length == 0) problem = "Say where it came from: each of the collection's facts needs its source.";
        else if (fact.Drawn == FactDrawing.Painted && fact.Feature.Length == 0) problem = "Choose the painted area it is drawn on, or draw it another way.";
        else
        {
            string written = FactWriting.Keep(_pack, CollectionFactsFile(), fact, _factChanging?.Id ?? "", FeaturesForFactCheck);
            if (written.Length > 0) problem = written.StartsWith("fact '") || written.StartsWith("a fact ") ? PlainProblem(written) : written;
        }
        _factProblem.Text = problem;
        _factProblem.Visible = problem.Length > 0;
        if (problem.Length > 0) return problem;
        _factWindow.Hide();
        StudyScansChanged();
        RefreshFacts();
        return "";
    }

    private void RemoveFactInWindow()
    {
        if (_factChanging == null) return;
        if (_factForCollection)
        {
            AskRemoveCollectionFact(_factChanging);
            return;
        }
        _ownFacts.Remove(_factChanging.Id);
        SaveOwnFacts();
        _factWindow.Hide();
        RefreshFacts();
    }

    // ---- From elsewhere: a mark's right-click, Test me on this landmark, the facts in brief (10c-3) ----

    /// <summary>
    /// A mark's right-click: Facts… and Add a fact… (S7-facts), and in author
    /// mode Add a fact to the collection… (S7-write). Only for a mark on the
    /// bone (a point, a line, an area or paint) of the scan on show, never
    /// during a session.
    /// </summary>
    private List<Bones.Ui.BarLine> MarkFactLines(Annotation feature)
    {
        List<Bones.Ui.BarLine> lines = new();
        if (_pack == null || _modelPanel.Model is not { } model || StudySessionOn || StudyHidesScan || !LandmarkChecklist.MarkingKinds.Contains(feature.Kind)) return lines;
        string landmarkId = LandmarkChecklist.LandmarkOfMark(_pack, model.Bone, feature);
        string boneName = Bones.Core.Study.StudyNames.InSentence(_pack.BoneName(model.Bone));
        string landmark = landmarkId.Length > 0 && _pack.LandmarkById(landmarkId) is { } found ? (found.En.Length > 0 ? found.En : found.Id).ToLowerInvariant() : "";
        lines.Add(Bones.Ui.BarLine.Item(BarMarkFacts, "Facts…", landmark.Length > 0
            ? $"Open Facts on the right edge on the {landmark}: what attaches there, what passes, what it meets, what is felt through the skin, what is at risk if it breaks; the collection's facts, then your own"
            : $"Open Facts on the right edge with this mark chosen: it is none of the {boneName}'s landmarks, so the bone's facts are shown (or those drawn on this painted area)"));
        lines.Add(Bones.Ui.BarLine.Item(BarMarkAddFact, "Add a fact…", landmark.Length > 0
            ? $"Add a fact of your own about the {landmark}: kept on this computer with your marks, never in the collection"
            : $"Add a fact of your own about the {boneName} (this mark is none of its landmarks): kept on this computer with your marks, never in the collection"));
        if (IsAuthoring())
            lines.Add(Bones.Ui.BarLine.Item(BarMarkAddCollectionFact, "Add a fact to the collection…", landmark.Length > 0
                ? $"Add a fact about the {landmark} to the collection: written into the pack's facts file, with its source; everyone with the collection sees it"
                : $"Add a fact about the {boneName} to the collection: written into the pack's facts file, with its source; everyone with the collection sees it"));
        return lines;
    }

    /// <summary>A mark's right-click › Facts… (S7-facts): the right edge and Facts opened, the mark chosen, Facts' heading brought to the top of the parts.</summary>
    private void ShowFactsOf(string markId)
    {
        if (_modelPanel.Model == null || markId.Length == 0 || _modelPanel.AllAnnotations().All(a => a.Id != markId)) return;
        _modelPanel.Select(markId);
        ShowFactsPart();
    }

    /// <summary>The model's menu › Mark › Facts… (S7-attach), and a mark's Facts…: the right edge and Facts opened on the mark chosen (the bone's with none), Facts' heading brought to the top of the parts.</summary>
    private void ShowFactsPart()
    {
        if (_modelPanel.Model == null) return;
        _rightDock.Collapsed = false;
        WindowChanged();
        if (!_factsPart.Open)
        {
            _factsPart.Open = true;
            SaveLayout();
        }
        RefreshFacts();
        // Once laid out, Facts' heading goes to the top of the panel, so that as much of it as fits is seen.
        Later(() =>
        {
            if (!_factsPart.IsInsideTree()) return;
            ScrollContainer scroll = _modelPanel.Parts.GetParent<ScrollContainer>();
            scroll.ScrollVertical = Mathf.RoundToInt(_factsPart.Position.Y);
        });
    }

    /// <summary>A mark's right-click › Add a fact… (one's own) or Add a fact to the collection… (author mode): Facts opened on the mark, then the window, as + Add a fact… opens it.</summary>
    private void AddFactAboutMark(string markId, bool collection)
    {
        ShowFactsOf(markId);
        if (_modelPanel.SelectedId != markId) return;
        OpenFactWindow(null, aboutTheBone: false, collection: collection && IsAuthoring());
    }

    /// <summary>Test me on this landmark (S7-facts): a session on the landmark chosen, on this scan alone, its questions those about the landmark (core LandmarkTest).</summary>
    private void TestLandmark()
    {
        if (_pack == null || _specimenOnShow == null || _modelPanel.Model is not { } model || _factsSheet?.Landmark is not { } landmark || StudySessionOn) return;
        List<Annotation> its = LandmarkTest.Marks(_pack, model.Bone, _modelPanel.AllAnnotations(), landmark.Id);
        if (!LandmarkTest.CanTest(its))
        {
            Notice("Test me on this landmark: " + LandmarkTest.Tip(landmark.En, false) + ".");
            return;
        }
        StopTour();
        LeaveLearn();
        _modelPanel.Select("");
        List<string> ids = its.Select(m => m.Id).ToList();
        string landmarkId = landmark.Id;
        StartStudySession(LandmarkTest.Options(), LandmarkTest.SessionName, onlyScan: _specimenOnShow.Id, keep: questions => LandmarkTest.Keep(questions, landmarkId, ids));
    }

    /// <summary>
    /// A landmark's facts in brief (10c-3; S7-facts' note): under a step's
    /// note in Learn this bone, and after an answer in a session. FACTS, the
    /// collection's by kind (an attachment with its key, each line's source
    /// its tip), then one's own under YOURS. Hidden when there are none.
    /// </summary>
    private void FillFactsBrief(VBoxContainer box, FactSheet? sheet)
    {
        foreach (Node child in box.GetChildren())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
        box.Visible = sheet != null && _pack != null;
        if (sheet == null || _pack == null) return;
        Label heading = FactsHeading("FACTS", 11, Bones.Ui.Look.Dim, "FactsHeading", 6);
        heading.MouseFilter = Control.MouseFilterEnum.Stop;
        heading.TooltipText = Bones.Ui.Tips.Text($"What is known about {Bones.Core.Study.StudyNames.WithThe(sheet.Title)}: the collection's facts, written by the team, each with its source, then your own. Facts, on the right edge, has them all");
        box.AddChild(heading);
        int number = 0;
        foreach (FactSheetGroup group in sheet.Collection)
        {
            box.AddChild(FactsHeading(group.Heading, 10, Bones.Ui.Look.Quiet, "Heading_" + group.Kind, 2));
            foreach (FactSheetLine line in group.Lines) box.AddChild(FactsLine(line, "CollectionLine" + number++));
        }
        if (sheet.Yours.Count == 0) return;
        box.AddChild(FactsHeading("YOURS", 10, Bones.Ui.Look.Quiet, "Yours", 2));
        int own = 0;
        foreach (Fact fact in sheet.Yours)
        {
            string words = FactLookup.Line(_pack, fact);
            if (FactKinds.IsText(fact.Kind)) words = "\u201c" + words + "\u201d";
            Label line = FactsText(words, 13, Bones.Ui.Look.Text, "Own" + own++);
            line.MouseFilter = Control.MouseFilterEnum.Stop;
            line.TooltipText = Bones.Ui.Tips.Text(fact.Source.Trim().Length > 0 ? "Your own fact, from " + fact.Source.Trim() : "Your own fact");
            box.AddChild(line);
        }
    }

    /// <summary>A step of Learn this bone: the facts of the landmark its mark stands for, or none.</summary>
    private FactSheet? LearnFactsOf(LearnStep step) =>
        _pack != null && BoneOnShow is { } bone && _specimenOnShow != null
            ? FactSheets.WithMark(_pack, _ownFacts.Facts, bone, _specimenOnShow.Id, _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == step.MarkId))
            : null;

    private string _sessionFactsKey = "";

    /// <summary>After an answer in a session: the facts of the landmark the question was about (a feature named, found, traced or painted), or none.</summary>
    private void ShowSessionFacts(Question question)
    {
        string markId = LandmarkTest.AnsweredMark(question);
        string key = $"{question.SpecimenId}|{markId}|{_modelPanel.Model?.Specimen.Id}|{_pack?.Facts.Count}|{_ownFacts.Facts.Count}";
        if (key == _sessionFactsKey) return;
        _sessionFactsKey = key;
        FactSheet? sheet = null;
        if (markId.Length > 0 && _pack != null && _modelPanel.Model is { } model && model.Specimen.Id == question.SpecimenId)
            sheet = FactSheets.WithMark(_pack, _ownFacts.Facts, model.Bone, model.Specimen.Id, _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == markId));
        FillFactsBrief(_sessionFacts, sheet);
    }
}
