// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones.Ui;

/// <summary>A scan, or a generic model, as listed in one of the groups the app makes by itself.</summary>
public sealed record AutoRow(string ScanId, string Name, string Tip, IReadOnlyList<string> Colours, int Stars, bool Dim, bool Generic = false);

/// <summary>One of the groups the app makes by itself: scans from one source, with one rating, and so on.</summary>
public sealed record AutoGroup(string Id, string Name, string Colour, string Tip, IReadOnlyList<AutoRow> Rows, Texture2D? Icon = null);

/// <summary>What a bookmark keeps of the view on show: the scan, what its bone is called, how it is being looked at, and the view panels open over it (VP-4; null where they are not kept, as in each scan's last view).</summary>
public sealed record BookmarkView(string Scan, string BoneName, double[] Orientation, double Distance, double[] Centre, string Surface = "", string Section = "",
    IReadOnlyList<KeptPanel>? Panels = null);

/// <summary>
/// The person's bookmarks. A button keeps the view on show; the list
/// below goes to a bookmark at a click and is where bookmarks are kept in
/// order: folders, dragging, several chosen at once, a search box,
/// sorting, notes, colours, number keys, taking changes back, and files
/// to share them. Everything is also on a right-click menu and on
/// buttons large enough for a fingertip.
/// </summary>
public partial class BookmarksPanel : VBoxContainer
{
    /// <summary>The person chose a bookmark to go to.</summary>
    public event Action<string>? Chosen;
    /// <summary>Open into existing view (D-221): the bookmark's scan in a view panel over the scan on show, seen as the bookmark keeps it.</summary>
    public event Action<string>? OpenInViewWanted;
    /// <summary>The list was changed here and should be saved.</summary>
    public event Action? ListChanged;
    /// <summary>A folder is to be played as a tour (L-32): its id.</summary>
    public event Action<string>? TourWanted;
    /// <summary>A bookmark was made, or pointed at the view on show: its picture should be taken.</summary>
    public event Action<string>? PictureWanted;
    /// <summary>A setting of the section itself changed (pictures on or off) and should be kept.</summary>
    public event Action? LayoutChanged;

    /// <summary>What to show for a bookmark's scan: the bone's name, or null if the scan is no longer there.</summary>
    public Func<string, string?>? ScanName { get; set; }
    /// <summary>The groups the app makes by itself, listed under the person's own bookmarks: scans by source, by rating, and so on.</summary>
    public Func<IReadOnlyList<AutoGroup>>? AutoGroups { get; set; }
    /// <summary>A scan in one of the app's own groups was clicked: show it.</summary>
    public event Action<string>? ScanChosen;
    /// <summary>A scan in one of the app's own groups was right-clicked, at this place on the screen.</summary>
    public event Action<string, Vector2>? ScanMenuWanted;
    /// <summary>One of the app's own groups was right-clicked, at this place on the screen.</summary>
    public event Action<string, Vector2>? GroupMenuWanted;
    private const string AutoMark = "~", AutoGroupMark = "~g:", AutoScanMark = "~s:";
    private bool _showAutoGroups = true;
    private readonly HashSet<string> _openAutoGroups = new();

    /// <summary>Whether the app's own groups are listed under the bookmarks.</summary>
    public bool ShowAutoGroups
    {
        get => _showAutoGroups;
        set
        {
            if (_showAutoGroups == value) return;
            _showAutoGroups = value;
            if (_tree != null) Fill();
        }
    }

    /// <summary>The app's own groups that stand open, as one line of text to keep between runs.</summary>
    public string OpenAutoGroups
    {
        get => string.Join("|", _openAutoGroups.OrderBy(id => id));
        set
        {
            _openAutoGroups.Clear();
            foreach (string id in value.Split('|', StringSplitOptions.RemoveEmptyEntries)) _openAutoGroups.Add(id);
            if (_tree != null) Fill();
        }
    }

    /// <summary>The app's own groups as listed now: each group's id and the scans under it. For tests and for the menus.</summary>
    public List<(string Group, List<string> Scans)> AutoGroupsListed { get; } = new();

    private static bool IsAuto(string id) => id.StartsWith(AutoMark);
    private static string AutoScanOf(string id) => id.StartsWith(AutoScanMark) ? id[(id.IndexOf('|') + 1)..] : "";
    private static string AutoGroupOf(string id) =>
        id.StartsWith(AutoGroupMark) ? id[AutoGroupMark.Length..] : id.StartsWith(AutoScanMark) ? id[AutoScanMark.Length..id.IndexOf('|')] : "";

    /// <summary>Open or close one of the app's own groups, as clicking its arrow does.</summary>
    public void SetAutoGroupOpen(string groupId, bool open)
    {
        if (open ? !_openAutoGroups.Add(groupId) : !_openAutoGroups.Remove(groupId)) return;
        Fill();
        LayoutChanged?.Invoke();
    }

    /// <summary>Click a scan in one of the app's own groups, as the pointer does.</summary>
    public bool ChooseAutoScan(string groupId, string scanId)
    {
        if (RowOf(AutoScanMark + groupId + "|" + scanId) == null) return false;
        ScanChosen?.Invoke(scanId);
        return true;
    }

    /// <summary>The scan on show and the way it is being looked at; null when no scan is on show.</summary>
    public Func<BookmarkView?>? ViewOnShow { get; set; }
    /// <summary>The small picture kept for a bookmark; null if there is none.</summary>
    public Func<string, Texture2D?>? PictureOf { get; set; }

    /// <summary>The colours offered for a bookmark: the app's one list, which Preferences › Colours changes.</summary>
    public static (string Name, string Hex)[] Palette => ColourList.List;
    /// <summary>The colour menu's last line, Other…: the palette for any colour.</summary>
    private const int MenuColourOther = 190;

    private const string DragMark = "bones-bookmarks:";
    /// <summary>The search box shows once there are this many bookmarks.</summary>
    public const int SearchFrom = 6;
    private const int MenuGo = 1, MenuRename = 2, MenuReplace = 3, MenuDuplicate = 4, MenuNote = 5, MenuDelete = 6, MenuNewFolder = 7, MenuAddHere = 8,
        MenuFolderKeep = 9, MenuFolderAll = 10, MenuSelectAll = 11, MenuPictures = 12, MenuAutoGroups = 17, MenuImport = 13, MenuExport = 14, MenuUndo = 15, MenuRedo = 16, MenuOpenInView = 18, MenuTour = 19, MenuFolderExport = 20,
        MenuColour = 100, MenuKey = 200, MenuMoveTop = 300, MenuMoveNew = 301, MenuMoveFolder = 310, MenuSort = 400, MenuSortFolder = 410;

    private BookmarkList _list = new();
    private readonly EditHistory _history = new();
    private BookmarkTree _tree = null!;
    private LineEdit _search = null!;
    private Button _add = null!, _rename = null!, _update = null!, _up = null!, _down = null!, _delete = null!, _itemMore = null!, _undo = null!, _redo = null!;
    private MenuButton _more = null!;
    private Label _status = null!;
    private PopupMenu _menu = null!, _colourMenu = null!, _keyMenu = null!, _moveMenu = null!, _sortFolderMenu = null!, _sortMenu = null!;
    private AcceptDialog? _noteDialog;
    private TextEdit? _noteText;
    private string _noteFor = "";
    private FileDialog? _fileDialog;
    private bool _fileDialogSaves;
    private bool _filling;
    private bool _updateQueued;
    private bool _showPictures = true;
    private bool _canAdd = true;
    private string _said = "";
    private string _menuFolder = "";
    private Vector2 _pressAt;
    private string _pressOn = "";
    private readonly List<string> _menuFolders = new();

    private const string AddTip = "Keep this scan and this view of it (which way it is turned, the zoom and the spot in the middle), with any view panels open over it, to come back to. Ctrl+D";

    // ---- What the rest of the app reads and sets ----------------------------------

    /// <summary>The first bookmark chosen in the list; empty if none is.</summary>
    public string SelectedId => SelectedBookmarks().FirstOrDefault() ?? "";
    /// <summary>Every bookmark chosen in the list, top to bottom.</summary>
    public IReadOnlyList<string> SelectedIds => SelectedBookmarks();
    /// <summary>How many bookmarks the list is showing (fewer than there are, while a search is on).</summary>
    public int RowCount { get; private set; }
    public string Search => _search?.Text ?? "";
    public string StatusText => _status?.Text ?? "";
    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;
    /// <summary>The list itself, for sending it the pointer and the keys in tests.</summary>
    public Tree List => _tree;
    /// <summary>Where the last drop landed, in words: for tests and fault-finding.</summary>
    public string LastDrop { get; private set; } = "";
    public bool MenuIsOpen => _menu.Visible;
    /// <summary>True while the menus under the right-click menu and under "More" are all still there.</summary>
    /// <summary>A scan is on show for a bookmark's scan to be opened beside, in a view panel (Open into existing view).</summary>
    public bool CanOpenInView { get; set; }

    public bool SubmenusAreAlive => new[] { _colourMenu, _keyMenu, _moveMenu, _sortFolderMenu, _sortMenu }.All(m => IsInstanceValid(m) && !m.IsQueuedForDeletion());
    public void CloseMenu() => _menu.Hide();

    public bool CanAdd
    {
        get => _canAdd;
        set
        {
            _canAdd = value;
            if (_add == null) return;
            _add.Disabled = !value;
            _add.TooltipText = Bones.Ui.Tips.Text(value ? AddTip : "Choose a scan first: a bookmark keeps a scan and the way you were looking at it");
            QueueUpdate();
        }
    }

    /// <summary>Show each bookmark's small picture beside its name.</summary>
    public bool ShowPictures
    {
        get => _showPictures;
        set
        {
            if (_showPictures == value) return;
            _showPictures = value;
            if (_tree != null) Fill();
        }
    }

    // ---- Building -----------------------------------------------------------------

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 6);
        SizeFlagsVertical = SizeFlags.ExpandFill;

        HBoxContainer top = new();
        top.AddThemeConstantOverride("separation", 4);
        AddChild(top);
        _add = NewButton("Bookmark this view", AddTip, () => AddCurrent());
        _add.CustomMinimumSize = new Vector2(0f, 36f);
        _add.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(_add);
        _more = new MenuButton
        {
            Name = "MoreButton",
            Text = "More ▾",
            Flat = false,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(72f, 36f),
            TooltipText = Bones.Ui.Tips.Text("New folder, sorting, pictures in the list, bringing bookmarks in from a file or saving them to one, and taking changes back"),
        };
        Bones.Ui.Look.FontSize(_more, 14);
        _more.AboutToPopup += FillMoreMenu;
        _more.GetPopup().IdPressed += id => MenuAction((int)id);
        top.AddChild(_more);

        _search = new LineEdit
        {
            PlaceholderText = "Search bookmarks",
            ClearButtonEnabled = true,
            CustomMinimumSize = new Vector2(0f, 32f),
            TooltipText = Bones.Ui.Tips.Text("Show only the bookmarks whose name, note, folder or bone holds every word typed here"),
        };
        Bones.Ui.Look.FontSize(_search, 14);
        _search.TextChanged += _ => Fill();
        AddChild(_search);

        _tree = new BookmarkTree
        {
            HideRoot = true,
            Columns = 2,
            SelectMode = Tree.SelectModeEnum.Multi,
            AllowRmbSelect = true,
            CustomMinimumSize = new Vector2(0f, 110f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            ScrollHorizontalEnabled = false,
            DropModeFlags = (int)(Tree.DropModeFlagsEnum.OnItem | Tree.DropModeFlagsEnum.Inbetween),
            TooltipText = Bones.Ui.Tips.Text("Your bookmarks. Click one to go to that scan and that view of it. Right-click for more; drag to put them in order or into a folder"),
        };
        _tree.SetColumnExpand(0, true);
        _tree.SetColumnExpand(1, false);
        _tree.SetColumnCustomMinimumWidth(1, 58);
        Bones.Ui.Look.FontSize(_tree, 15);
        // Whatever the list tells us arrives while it is still dealing with the click or key that
        // caused it, when it must not be rebuilt. So each answer waits until the list has finished.
        _tree.MultiSelected += (_, _, _) => { if (!_filling) { _said = ""; QueueUpdate(); } };
        _tree.ItemActivated += () => Later(Activate);
        _tree.ItemEdited += () => Later(CommitRename);
        _tree.ItemCollapsed += item => { if (!_filling) Later(() => KeepFolded(item)); };
        _tree.ItemMouseSelected += (at, button) =>
        {
            if (button != (long)MouseButton.Right) return;
            string auto = SelectedAuto();
            Vector2 onScreen = _tree.GetScreenPosition() + at;
            if (AutoScanOf(auto).Length > 0) Later(() => ScanMenuWanted?.Invoke(AutoScanOf(auto), onScreen));
            else if (auto.StartsWith(AutoGroupMark)) Later(() => GroupMenuWanted?.Invoke(AutoGroupOf(auto), onScreen));
            else Later(() => OpenMenu(_tree.GlobalPosition + at));
        };
        _tree.EmptyClicked += (at, button) =>
        {
            if (button == (long)MouseButton.Right) Later(() => { _tree.DeselectAll(); OpenMenu(_tree.GlobalPosition + at); });
            else Later(() => { _tree.DeselectAll(); QueueUpdate(); });
        };
        _tree.GuiInput += OnListInput;
        _tree.DragBegan = BeginDrag;
        _tree.MayDrop = (at, data) => data.StartsWith(DragMark) && Search.Trim().Length == 0 && !IsAuto(IdAt(at));
        _tree.Dropped = Drop;
        _tree.TipAt = TipAt;
        AddChild(_tree);

        HBoxContainer row = new();
        row.AddThemeConstantOverride("separation", 4);
        AddChild(row);
        _rename = NewButton("Rename", "Give the chosen bookmark or folder another name: type it in the row and press Enter. F2", BeginRename);
        _update = NewButton("Update", "Make the chosen bookmark keep the scan and view on show now, in place of the one it had", () => ReplaceSelected());
        _up = NewButton("▲", "Move the chosen bookmark or folder up. Alt+Up", () => Move(up: true));
        _down = NewButton("▼", "Move the chosen bookmark or folder down. Alt+Down", () => Move(up: false));
        _delete = NewButton("Remove", "Remove the chosen bookmarks. The scans themselves are not touched. Delete key", DeleteSelected);
        _itemMore = NewButton("…", "More for what is chosen: note, colour, number key, move to a folder, make a copy", () => OpenMenu(_itemMore.GlobalPosition + new Vector2(0f, _itemMore.Size.Y)));
        _rename.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _update.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _delete.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (Button button in new[] { _rename, _update, _up, _down, _delete, _itemMore }) row.AddChild(button);

        HBoxContainer foot = new();
        foot.AddThemeConstantOverride("separation", 4);
        AddChild(foot);
        _status = new Label
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        Bones.Ui.Look.FontSize(_status, 13);
        _status.AddThemeColorOverride("font_color", Look.Quiet);
        foot.AddChild(_status);
        _undo = NewButton("Undo", "", () => Undo());
        _redo = NewButton("Redo", "", () => Redo());
        _undo.CustomMinimumSize = new Vector2(52f, 30f);
        _redo.CustomMinimumSize = new Vector2(52f, 30f);
        foot.AddChild(_undo);
        foot.AddChild(_redo);

        _menu = new PopupMenu();
        _menu.IdPressed += id => MenuAction((int)id);
        AddChild(_menu);
        _colourMenu = NewSubmenu();
        _keyMenu = NewSubmenu();
        _moveMenu = NewSubmenu();
        _sortFolderMenu = NewSubmenu();
        _sortMenu = new PopupMenu();
        _sortMenu.IdPressed += id => MenuAction((int)id);
        _more.GetPopup().AddChild(_sortMenu);
        Fill();
    }

    private PopupMenu NewSubmenu()
    {
        PopupMenu menu = new();
        menu.IdPressed += id => MenuAction((int)id);
        _menu.AddChild(menu);
        return menu;
    }

    private static Button NewButton(string text, string tip, Action pressed)
    {
        Button button = new() { Text = text, TooltipText = Bones.Ui.Tips.Text(tip), FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(38f, 34f) };
        Bones.Ui.Look.FontSize(button, 14);
        button.Pressed += pressed;
        return button;
    }

    private void Later(Action action) => Callable.From(action).CallDeferred();

    private void QueueUpdate()
    {
        if (_updateQueued) return;
        _updateQueued = true;
        Later(() => { _updateQueued = false; UpdateButtons(); });
    }

    // ---- The list -----------------------------------------------------------------

    /// <summary>Forget what can be taken back: the list was changed from outside (a scan was renamed), and an older state would undo that.</summary>
    public void ForgetUndo()
    {
        _history.Clear();
        UpdateButtons();
    }

    /// <summary>Show a list of bookmarks, with one of them chosen if it is there. What was done to an earlier list can no longer be taken back.</summary>
    public void Show(BookmarkList list, string selectId = "")
    {
        if (!ReferenceEquals(list, _list)) _history.Clear();
        _list = list;
        if (_tree != null) Fill(selectId.Length > 0 ? new[] { selectId } : Array.Empty<string>());
    }

    /// <summary>Draw the rows again from the list. Never called while the list itself is in the middle of a click.</summary>
    private void Fill(IEnumerable<string>? select = null)
    {
        HashSet<string> chosen = new(select ?? SelectedAll());
        string search = Search.Trim();
        TreeItem? firstChosen = null;
        _filling = true;
        try
        {
            _tree.Clear();
            TreeItem root = _tree.CreateItem();
            RowCount = 0;

            void AddRow(TreeItem parent, Bookmark bookmark)
            {
                TreeItem item = _tree.CreateItem(parent);
                string? scan = ScanName?.Invoke(bookmark.Scan);
                item.SetText(0, bookmark.Name);
                item.SetMetadata(0, bookmark.Id);
                item.SetEditable(0, false);
                item.SetSelectable(1, false);
                item.SetTextAlignment(1, HorizontalAlignment.Right);
                item.SetCustomFontSize(1, 12);
                item.SetText(1, (bookmark.Note.Length > 0 ? "note " : "") + (bookmark.Key > 0 ? "Ctrl+" + bookmark.Key : ""));
                item.SetCustomColor(1, Look.Quiet);
                if (_showPictures && PictureOf?.Invoke(bookmark.Id) is { } picture)
                {
                    item.SetIcon(0, picture);
                    item.SetIconMaxWidth(0, 44);
                }
                if (bookmark.Colour.Length > 0)
                {
                    Color tint = new(bookmark.Colour) { A = 0.26f };
                    item.SetCustomBgColor(0, tint);
                    item.SetCustomBgColor(1, tint);
                }
                if (scan == null) item.SetCustomColor(0, Look.SetAside);
                string tip = scan != null ? $"{bookmark.Name}\n{scan}" : $"{bookmark.Name}\nIts scan is no longer here.";
                if (bookmark.Surface == BookmarkSurface.PlainBone) tip += "\nShown as plain bone";
                else if (bookmark.Surface == BookmarkSurface.SeeThrough) tip += "\nShown see-through";
                if (bookmark.Section.Length > 0) tip += "\nWith a slice";
                if (bookmark.Panels.Count > 0) tip += bookmark.Panels.Count == 1 ? "\nWith a view panel" : $"\nWith {bookmark.Panels.Count} view panels";
                if (bookmark.Note.Length > 0) tip += "\n\n" + bookmark.Note;
                tip += "\n\nClick to go to it. Right-click for more.";
                item.SetTooltipText(0, Bones.Ui.Tips.Text(tip));
                item.SetTooltipText(1, Bones.Ui.Tips.Text(tip));
                if (chosen.Contains(bookmark.Id))
                {
                    item.Select(0);
                    firstChosen ??= item;
                }
                RowCount++;
            }

            foreach (BookmarkFolder folder in _list.Folders)
            {
                List<Bookmark> inside = _list.In(folder.Id).ToList();
                List<Bookmark> rows = inside.Where(b => _list.Matches(b, search, ScanName)).ToList();
                if (search.Length > 0 && rows.Count == 0) continue;
                TreeItem item = _tree.CreateItem(root);
                item.SetText(0, folder.Name);
                item.SetMetadata(0, folder.Id);
                item.SetEditable(0, false);
                item.SetSelectable(1, false);
                item.SetTextAlignment(1, HorizontalAlignment.Right);
                item.SetCustomFontSize(1, 12);
                item.SetText(1, inside.Count.ToString());
                item.SetCustomColor(0, Look.Text);
                item.SetCustomColor(1, Look.Quiet);
                item.SetCustomBgColor(0, Look.RowTint);
                item.SetCustomBgColor(1, Look.RowTint);
                string tip = $"Folder: {folder.Name} ({(inside.Count == 1 ? "1 bookmark" : inside.Count + " bookmarks")}). Drag bookmarks onto it; right-click for more.";
                item.SetTooltipText(0, Bones.Ui.Tips.Text(tip));
                item.SetTooltipText(1, Bones.Ui.Tips.Text(tip));
                foreach (Bookmark bookmark in rows) AddRow(item, bookmark);
                // While a search is on, every folder with something found in it stands open.
                item.Collapsed = search.Length == 0 && folder.Folded;
                if (chosen.Contains(folder.Id))
                {
                    item.Select(0);
                    firstChosen ??= item;
                }
            }
            foreach (Bookmark bookmark in _list.In("").Where(b => _list.Matches(b, search, ScanName))) AddRow(root, bookmark);
            AddAutoGroups(root, search);
        }
        finally
        {
            _filling = false;
        }
        if (select != null && firstChosen != null) _tree.ScrollToItem(firstChosen);
        UpdateButtons();
    }

    /// <summary>
    /// The groups the app makes by itself, under a heading of their own
    /// below the person's bookmarks. Their rows go to a scan; they are
    /// not bookmarks, and cannot be renamed, moved or deleted here.
    /// </summary>
    private void AddAutoGroups(TreeItem root, string search)
    {
        AutoGroupsListed.Clear();
        if (!_showAutoGroups || AutoGroups?.Invoke() is not { Count: > 0 } groups) return;
        bool headed = false;
        foreach (AutoGroup group in groups)
        {
            List<AutoRow> rows = search.Length == 0 || group.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                ? group.Rows.ToList() : group.Rows.Where(r => r.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            if (rows.Count == 0) continue;
            if (!headed)
            {
                TreeItem heading = _tree.CreateItem(root);
                heading.SetText(0, "Groups made for you");
                heading.SetMetadata(0, AutoMark + "heading");
                heading.SetSelectable(0, false);
                heading.SetSelectable(1, false);
                heading.SetCustomFontSize(0, 12);
                heading.SetCustomColor(0, Look.Dim);
                heading.SetTooltipText(0, Bones.Ui.Tips.Text("The app keeps these groups by itself: your scans by where they are from, by your ratings and colour codes, and those whose bone is still to be settled. "
                    + "Click a scan to show it; right-click it to manage it. \"More\" hides these groups"));
                headed = true;
            }
            TreeItem item = _tree.CreateItem(root);
            item.SetText(0, group.Name);
            item.SetMetadata(0, AutoGroupMark + group.Id);
            item.SetEditable(0, false);
            item.SetSelectable(1, false);
            item.SetTextAlignment(1, HorizontalAlignment.Right);
            item.SetCustomFontSize(1, 12);
            item.SetText(1, group.Rows.Count.ToString());
            item.SetCustomColor(0, Look.Text);
            item.SetCustomColor(1, Look.Quiet);
            if (group.Icon != null) item.SetIcon(0, group.Icon);
            else if (group.Colour.Length > 0) item.SetIcon(0, Swatches.Square(group.Colour, 14));
            Color tint = group.Colour.Length > 0 ? Swatches.ColourOf(group.Colour) with { A = 0.22f } : Look.RowTint;
            item.SetCustomBgColor(0, tint);
            item.SetCustomBgColor(1, tint);
            string tip = $"{group.Name} ({ModelWords.Of(group.Rows.Count(r => !r.Generic), group.Rows.Count(r => r.Generic))}). {group.Tip}. Kept by the app: it changes as your scans do.";
            item.SetTooltipText(0, Bones.Ui.Tips.Text(tip));
            item.SetTooltipText(1, Bones.Ui.Tips.Text(tip));
            List<string> listed = new();
            foreach (AutoRow row in rows)
            {
                TreeItem line = _tree.CreateItem(item);
                line.SetText(0, row.Name);
                line.SetMetadata(0, AutoScanMark + group.Id + "|" + row.ScanId);
                line.SetEditable(0, false);
                line.SetSelectable(1, false);
                if (Swatches.Bars(row.Colours) is { } bars) line.SetIcon(0, bars);
                if (Swatches.Stars(row.Stars) is { } stars) line.SetIcon(1, stars);
                if (row.Dim) line.SetCustomColor(0, Look.SetAside);
                line.SetTooltipText(0, Bones.Ui.Tips.Text(row.Tip + "\n\nClick to show it. Right-click to manage it."));
                line.SetTooltipText(1, Bones.Ui.Tips.Text(row.Stars > 0 ? $"You rated it {row.Stars} of 5" : ""));
                listed.Add(row.ScanId);
            }
            AutoGroupsListed.Add((group.Id, listed));
            item.Collapsed = search.Length == 0 && !_openAutoGroups.Contains(group.Id);
        }
    }

    /// <summary>The bookmarks and folders chosen in the list. Rows of the app's own groups are not the person's to change, and are never among them.</summary>
    private List<string> SelectedAll()
    {
        List<string> ids = new();
        if (_tree == null) return ids;
        for (TreeItem? item = _tree.GetNextSelected(null); item != null; item = _tree.GetNextSelected(item))
            if (!IsAuto(item.GetMetadata(0).AsString())) ids.Add(item.GetMetadata(0).AsString());
        return ids;
    }

    /// <summary>The row of one of the app's own groups that is chosen, when just one row is.</summary>
    private string SelectedAuto()
    {
        if (_tree == null) return "";
        TreeItem? first = _tree.GetNextSelected(null);
        if (first == null || _tree.GetNextSelected(first) != null) return "";
        string id = first.GetMetadata(0).AsString();
        return IsAuto(id) ? id : "";
    }

    private List<string> SelectedBookmarks() => SelectedAll().Where(id => !_list.IsFolder(id)).ToList();
    private List<string> SelectedFolders() => SelectedAll().Where(_list.IsFolder).ToList();

    private TreeItem? RowOf(string id)
    {
        TreeItem? Find(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetMetadata(0).AsString() == id) return item;
                if (Find(item.GetFirstChild()) is { } below) return below;
            }
            return null;
        }
        return id.Length == 0 ? null : Find(_tree.GetRoot()?.GetFirstChild());
    }

    /// <summary>Choose one bookmark (or folder) in the list without going to it. The rows are not drawn again.</summary>
    public void Select(string id) => SelectMany(new[] { id });

    /// <summary>Choose several rows in the list.</summary>
    public void SelectMany(IEnumerable<string> ids)
    {
        if (_tree == null) return;
        List<string> wanted = ids.ToList();
        // A row hidden by the search, or inside a closed folder, is brought into view first.
        if (wanted.Any(id => RowOf(id) == null) && Search.Length > 0)
        {
            _search.Text = "";
            Fill(wanted);
            return;
        }
        _filling = true;
        try
        {
            _tree.DeselectAll();
            TreeItem? first = null;
            foreach (string id in wanted)
            {
                if (RowOf(id) is not { } row) continue;
                for (TreeItem? parent = row.GetParent(); parent != null && parent != _tree.GetRoot(); parent = parent.GetParent()) parent.Collapsed = false;
                row.Select(0);
                first ??= row;
            }
            if (first != null) _tree.ScrollToItem(first);
        }
        finally
        {
            _filling = false;
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (_tree == null) return;
        List<string> bookmarks = SelectedBookmarks(), folders = SelectedFolders();
        bool one = bookmarks.Count + folders.Count == 1, searching = Search.Trim().Length > 0;
        _rename.Disabled = !one;
        _update.Disabled = !(bookmarks.Count == 1 && folders.Count == 0 && _canAdd);
        _delete.Disabled = bookmarks.Count + folders.Count == 0;
        _itemMore.Disabled = false;
        _up.Disabled = !one || searching || !CanMove(one ? bookmarks.Concat(folders).First() : "", up: true);
        _down.Disabled = !one || searching || !CanMove(one ? bookmarks.Concat(folders).First() : "", up: false);
        _undo.Disabled = !_history.CanUndo;
        _redo.Disabled = !_history.CanRedo;
        _undo.TooltipText = Bones.Ui.Tips.Text(_history.CanUndo ? $"Take back: {_history.UndoWhat}. Ctrl+Z while the list has the keys" : "Nothing to take back yet");
        _redo.TooltipText = Bones.Ui.Tips.Text(_history.CanRedo ? $"Put back: {_history.RedoWhat}. Ctrl+Y while the list has the keys" : "Nothing to put back");

        // The search box earns its place once there are enough bookmarks to lose one among.
        _search.Visible = _list.Bookmarks.Count >= SearchFrom || Search.Length > 0;

        int all = _list.Bookmarks.Count, chosen = bookmarks.Count;
        string count = all == 0 ? "No bookmarks yet. Turn a scan the way you want it, then press Bookmark this view."
            : searching ? $"{RowCount} of {all} shown" : all == 1 ? "1 bookmark" : $"{all} bookmarks";
        if (chosen > 1) count += $" · {chosen} chosen";
        _status.Text = _said.Length > 0 ? _said : count;
    }

    private bool CanMove(string id, bool up)
    {
        if (id.Length == 0) return false;
        if (_list.IsFolder(id))
        {
            int at = _list.Folders.FindIndex(f => f.Id == id);
            return up ? at > 0 : at >= 0 && at < _list.Folders.Count - 1;
        }
        if (_list.Find(id) is not { } bookmark) return false;
        List<Bookmark> group = _list.In(bookmark.Folder).ToList();
        int place = group.FindIndex(b => b.Id == id);
        return up ? place > 0 : place < group.Count - 1;
    }

    // ---- Changes, each of which can be taken back -------------------------------------

    private void Record(string what) => _history.Record(what, _list.ToText());

    private void Changed(string said, IEnumerable<string>? select = null)
    {
        _said = said;
        ListChanged?.Invoke();
        Fill(select);
    }

    /// <summary>Take back the last change to the bookmarks. Returns false when there is nothing to take back.</summary>
    public bool Undo() => Step(back: true);

    /// <summary>Put back the change last taken back.</summary>
    public bool Redo() => Step(back: false);

    private bool Step(bool back)
    {
        if (!(back ? _history.CanUndo : _history.CanRedo)) return false;
        string what = back ? _history.UndoWhat : _history.RedoWhat;
        string? state = back ? _history.Undo(_list.ToText()) : _history.Redo(_list.ToText());
        if (state == null) return false;
        _list.Restore(state);
        Changed((back ? "Taken back: " : "Put back: ") + what + ".");
        return true;
    }

    /// <summary>Keep the scan and view on show, with the view panels open over it, as a new bookmark, at the end of the list or of a folder. Returns null when no scan is on show.</summary>
    public Bookmark? AddCurrent(string folder = "") => ViewOnShow?.Invoke() is { } view ? AddView(view, folder) : null;

    /// <summary>
    /// Keep a view as a new bookmark, at the end of the list or of a folder:
    /// the view on show, or a view panel's (VP-4), under a name of its own
    /// (the bone's when none is given), numbered when that name is taken. Its
    /// picture is asked for unless the window takes it itself.
    /// </summary>
    public Bookmark AddView(BookmarkView view, string folder = "", string? name = null, bool picture = true)
    {
        Record("bookmark a view");
        Bookmark bookmark = _list.Add(_list.NameFor(name ?? view.BoneName), view.Scan, view.Orientation, view.Distance, view.Centre, folder, view.Surface, view.Section, view.Panels);
        if (Search.Length > 0) _search.Text = "";
        if (_list.FindFolder(bookmark.Folder) is { Folded: true } closed) closed.Folded = false;
        if (picture) PictureWanted?.Invoke(bookmark.Id);
        Changed($"Bookmarked: {bookmark.Name}.", new[] { bookmark.Id });
        return bookmark;
    }

    /// <summary>Point the chosen bookmark at the scan and view on show.</summary>
    public bool ReplaceSelected()
    {
        List<string> chosen = SelectedBookmarks();
        if (chosen.Count != 1 || ViewOnShow?.Invoke() is not { } view || _list.Find(chosen[0]) is not { } bookmark) return false;
        Record($"update '{bookmark.Name}'");
        _list.Replace(bookmark.Id, view.Scan, view.Orientation, view.Distance, view.Centre, view.Surface, view.Section, view.Panels);
        PictureWanted?.Invoke(bookmark.Id);
        Changed($"'{bookmark.Name}' now keeps this view.", chosen);
        return true;
    }

    /// <summary>Start typing a new name in the chosen row.</summary>
    public void BeginRename()
    {
        List<string> chosen = SelectedAll();
        if (chosen.Count != 1 || RowOf(chosen[0]) is not { } row) return;
        row.SetEditable(0, true);
        _tree.SetSelected(row, 0);
        _tree.GrabFocus();
        _tree.EditSelected(true);
    }

    private void CommitRename()
    {
        if (_filling || _tree.GetEdited() is not { } item) return;
        string id = item.GetMetadata(0).AsString();
        item.SetEditable(0, false);
        RenameTo(id, item.GetText(0));
    }

    /// <summary>Rename the chosen bookmark or folder, as typing a new name in its row does.</summary>
    public bool RenameSelected(string name)
    {
        List<string> chosen = SelectedAll();
        return chosen.Count == 1 && RenameTo(chosen[0], name);
    }

    private bool RenameTo(string id, string name)
    {
        bool folder = _list.IsFolder(id);
        string was = folder ? _list.FindFolder(id)!.Name : _list.Find(id)?.Name ?? "";
        if (name.Trim().Length == 0 || name.Trim() == was)
        {
            // Nothing to change: the row goes back to showing the name it has.
            Fill(new[] { id });
            return false;
        }
        Record($"rename '{was}'");
        bool done = folder ? _list.RenameFolder(id, name) : _list.Rename(id, name);
        Changed($"Renamed to '{name.Trim()}'.", new[] { id });
        return done;
    }

    /// <summary>Move the chosen bookmark or folder one place up or down.</summary>
    public void Move(bool up)
    {
        List<string> chosen = SelectedAll();
        if (chosen.Count != 1 || Search.Trim().Length > 0 || !CanMove(chosen[0], up)) return;
        Record(up ? "move up" : "move down");
        _history.EndRun();
        _list.Move(chosen[0], up);
        Changed("", chosen);
    }

    /// <summary>Remove what is chosen: bookmarks go; a chosen folder is taken away and its bookmarks kept.</summary>
    public void DeleteSelected()
    {
        List<string> bookmarks = SelectedBookmarks(), folders = SelectedFolders();
        if (bookmarks.Count + folders.Count == 0) return;
        string what = bookmarks.Count == 1 && folders.Count == 0 ? $"remove '{_list.Find(bookmarks[0])?.Name}'"
            : folders.Count == 1 && bookmarks.Count == 0 ? $"remove the folder '{_list.FindFolder(folders[0])?.Name}'"
            : $"remove {bookmarks.Count + folders.Count} rows";
        Record(what);
        int gone = _list.Remove(bookmarks);
        foreach (string folder in folders) _list.RemoveFolder(folder, withBookmarks: false);
        string said = gone == 1 ? "Removed 1 bookmark." : gone > 1 ? $"Removed {gone} bookmarks." : "";
        if (folders.Count > 0) said = (said + (folders.Count == 1 ? " Removed 1 folder; its bookmarks were kept." : $" Removed {folders.Count} folders; their bookmarks were kept.")).Trim();
        Changed(said + " Undo takes it back.", Array.Empty<string>());
    }

    /// <summary>Take a folder away together with the bookmarks in it.</summary>
    public bool DeleteFolderAndContents(string folderId)
    {
        if (_list.FindFolder(folderId) is not { } folder) return false;
        int inside = _list.In(folderId).Count();
        Record($"remove the folder '{folder.Name}' and its bookmarks");
        _list.RemoveFolder(folderId, withBookmarks: true);
        Changed($"Removed the folder '{folder.Name}' and {(inside == 1 ? "1 bookmark" : inside + " bookmarks")}. Undo takes it back.", Array.Empty<string>());
        return true;
    }

    /// <summary>Make a copy of each chosen bookmark, straight after it.</summary>
    public int DuplicateSelected()
    {
        List<string> chosen = SelectedBookmarks();
        if (chosen.Count == 0) return 0;
        Record(chosen.Count == 1 ? $"copy '{_list.Find(chosen[0])?.Name}'" : $"copy {chosen.Count} bookmarks");
        List<string> copies = chosen.Select(id => _list.Duplicate(id)?.Id ?? "").Where(id => id.Length > 0).ToList();
        Changed(copies.Count == 1 ? "Made a copy." : $"Made {copies.Count} copies.", copies);
        return copies.Count;
    }

    /// <summary>Add a folder. With bookmarks chosen and <paramref name="withChosen"/>, they go into it.</summary>
    public BookmarkFolder NewFolder(string name = "", bool withChosen = false)
    {
        List<string> chosen = withChosen ? SelectedBookmarks() : new List<string>();
        Record("add a folder");
        BookmarkFolder folder = _list.AddFolder(name);
        if (chosen.Count > 0) _list.MoveTo(chosen, folder.Id);
        if (Search.Length > 0) _search.Text = "";
        Changed($"Added the folder '{folder.Name}'.", new[] { folder.Id });
        return folder;
    }

    /// <summary>Put the chosen bookmarks into a folder, or into none (empty id).</summary>
    public bool MoveSelectedTo(string folderId)
    {
        List<string> chosen = SelectedBookmarks();
        if (chosen.Count == 0) return false;
        string before = _list.ToText();
        if (!_list.MoveTo(chosen, folderId)) return false;
        _history.Record(chosen.Count == 1 ? "move a bookmark" : $"move {chosen.Count} bookmarks", before);
        if (_list.FindFolder(folderId) is { Folded: true } closed) closed.Folded = false;
        Changed(folderId.Length == 0 ? "Moved out of the folder." : $"Moved into '{_list.FindFolder(folderId)?.Name}'.", chosen);
        return true;
    }

    public bool SetColourSelected(string hex)
    {
        List<string> chosen = SelectedBookmarks();
        string before = _list.ToText();
        if (_list.SetColour(chosen, hex) == 0) return false;
        _history.Record("change the colour", before);
        Changed("", chosen);
        return true;
    }

    public bool SetKeySelected(int key)
    {
        List<string> chosen = SelectedBookmarks();
        if (chosen.Count != 1 || _list.Find(chosen[0]) is not { } bookmark) return false;
        string before = _list.ToText();
        if (!_list.SetKey(bookmark.Id, key)) return false;
        _history.Record("change the number key", before);
        Changed(key == 0 ? $"'{bookmark.Name}' has no number key now." : $"Ctrl+{key} now goes to '{bookmark.Name}'.", chosen);
        return true;
    }

    public bool SetNoteFor(string id, string note)
    {
        if (_list.Find(id) is not { } bookmark) return false;
        string before = _list.ToText();
        if (!_list.SetNote(id, note)) return false;
        _history.Record($"change the note on '{bookmark.Name}'", before);
        Changed("", new[] { id });
        return true;
    }

    /// <summary>Sort every folder and the bookmarks in no folder.</summary>
    public bool SortAll(BookmarkOrder order)
    {
        string before = _list.ToText();
        if (!_list.SortAll(order, ScanName)) { _said = "Already in that order."; UpdateButtons(); return false; }
        _history.Record("sort the bookmarks", before);
        Changed($"Sorted by {OrderWords(order)}.");
        return true;
    }

    /// <summary>Sort one folder, or the bookmarks in no folder (empty id).</summary>
    public bool SortFolder(string folderId, BookmarkOrder order)
    {
        string before = _list.ToText();
        if (!_list.Sort(folderId, order, ScanName)) { _said = "Already in that order."; UpdateButtons(); return false; }
        _history.Record("sort a folder", before);
        Changed($"Sorted by {OrderWords(order)}.");
        return true;
    }

    private static string OrderWords(BookmarkOrder order) => order switch
    {
        BookmarkOrder.Name => "name",
        BookmarkOrder.Bone => "bone",
        BookmarkOrder.NewestFirst => "date, newest first",
        _ => "when last used",
    };

    /// <summary>Draw the rows again: what a scan is called may have changed.</summary>
    public void Refresh()
    {
        if (_tree != null) Fill();
    }

    /// <summary>A bookmark's picture has just been taken: show it in its row. The rows are not drawn again, so a name being typed is not disturbed.</summary>
    public void RefreshPicture(string id)
    {
        if (_tree == null || !_showPictures || RowOf(id) is not { } row || PictureOf?.Invoke(id) is not { } picture) return;
        row.SetIcon(0, picture);
        row.SetIconMaxWidth(0, 44);
    }

    /// <summary>Show only the bookmarks that answer a search.</summary>
    public void SetSearch(string text)
    {
        _search.Text = text;
        Fill();
    }

    /// <summary>Save the chosen bookmarks (or all of them, when none is chosen) to a file.</summary>
    public bool ExportTo(string path)
    {
        List<string> chosen = SelectedBookmarks();
        try
        {
            BookmarkList copy = _list.Export(chosen.Count > 0 ? chosen : null);
            copy.Save(path);
            _said = copy.Bookmarks.Count == 1 ? "Saved 1 bookmark to the file." : $"Saved {copy.Bookmarks.Count} bookmarks to the file.";
            UpdateButtons();
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _said = "The file could not be written: " + e.Message;
            UpdateButtons();
            return false;
        }
    }

    /// <summary>
    /// Save this folder to a file… (S5-files, L-62): the folder's bookmarks,
    /// in their order, with the folder, to give someone a tour. Brought in
    /// on another computer as bookmarks already are, folder and all.
    /// </summary>
    public bool ExportFolderTo(string folderId, string path)
    {
        if (_list.FindFolder(folderId) is not { } folder) return false;
        try
        {
            BookmarkList copy = _list.Export(_list.In(folderId).Select(b => b.Id).ToList());
            copy.Save(path);
            _said = $"Saved the folder \"{folder.Name}\" to the file: " + (copy.Bookmarks.Count == 1 ? "1 bookmark." : $"{copy.Bookmarks.Count} bookmarks.");
            UpdateButtons();
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _said = "The file could not be written: " + e.Message;
            UpdateButtons();
            return false;
        }
    }

    /// <summary>A file name for a folder: its name in letters, digits, spaces, dots, dashes and underscores only.</summary>
    public static string FolderFileName(string name)
    {
        System.Text.StringBuilder safe = new();
        foreach (char c in name.Trim()) safe.Append(char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' ? c : ' ');
        string stem = string.Join(" ", safe.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return (stem.Length > 0 ? stem : "bones-tour") + ".json";
    }

    /// <summary>Bring in the bookmarks kept in a file, adding them to the list.</summary>
    public BookmarkImport ImportFrom(string path)
    {
        string before = _list.ToText();
        BookmarkImport result = _list.ImportFile(path);
        if (!result.Ok)
        {
            _said = result.Problem;
            UpdateButtons();
            return result;
        }
        if (result.Added == 0 && result.Folders == 0)
        {
            _said = result.AlreadyHere > 0 ? "Every bookmark in that file is already here." : "That file holds no bookmarks.";
            UpdateButtons();
            return result;
        }
        _history.Record("bring in bookmarks from a file", before);
        string said = result.Added == 1 ? "Brought in 1 bookmark" : $"Brought in {result.Added} bookmarks";
        if (result.AlreadyHere > 0) said += $" ({result.AlreadyHere} already here)";
        Changed(said + ".");
        return result;
    }

    // ---- The pointer and the keys -----------------------------------------------------

    private string IdAt(Vector2 at) => _tree.GetItemAtPosition(at)?.GetMetadata(0).AsString() ?? "";

    private void OnListInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                if (button.Pressed)
                {
                    // A plain click on a bookmark goes to it, once the button comes up without a drag.
                    // With Ctrl or Shift held the click only chooses rows, for doing something to several.
                    _tree.Dragging = false;
                    _pressAt = button.Position;
                    string id = IdAt(button.Position);
                    bool plain = !button.CtrlPressed && !button.ShiftPressed && !button.MetaPressed && !button.AltPressed && !button.DoubleClick;
                    _pressOn = plain && id.Length > 0 && !_list.IsFolder(id) && !id.StartsWith(AutoGroupMark) && id != AutoMark + "heading" ? id : "";
                }
                else
                {
                    string id = _pressOn;
                    _pressOn = "";
                    if (id.Length > 0 && !_tree.Dragging && button.Position.DistanceTo(_pressAt) < 10f && IdAt(button.Position) == id)
                    {
                        if (IsAuto(id)) Later(() => { if (AutoScanOf(id).Length > 0) ScanChosen?.Invoke(AutoScanOf(id)); });
                        else Later(() => { if (_list.Find(id) != null) Chosen?.Invoke(id); });
                    }
                }
                break;
            case InputEventKey { Pressed: true } key:
                OnListKey(key);
                break;
        }
    }

    private void OnListKey(InputEventKey key)
    {
        bool control = key.IsCommandOrControlPressed();
        Action? action = key.Keycode switch
        {
            Key.Delete => DeleteSelected,
            Key.F2 => BeginRename,
            Key.Z when control && !key.ShiftPressed => () => Undo(),
            Key.Z when control => () => Redo(),
            Key.Y when control => () => Redo(),
            Key.A when control => SelectEverything,
            Key.Up when key.AltPressed => () => Move(up: true),
            Key.Down when key.AltPressed => () => Move(up: false),
            Key.Escape when Search.Length > 0 => () => SetSearch(""),
            _ => null,
        };
        if (action == null) return;
        _tree.AcceptEvent();
        Later(action);
    }

    private void SelectEverything()
    {
        _filling = true;
        try
        {
            void All(TreeItem? item)
            {
                for (; item != null; item = item.GetNext())
                {
                    string id = item.GetMetadata(0).AsString();
                    if (IsAuto(id)) continue;
                    if (!_list.IsFolder(id)) item.Select(0);
                    All(item.GetFirstChild());
                }
            }
            _tree.DeselectAll();
            All(_tree.GetRoot()?.GetFirstChild());
        }
        finally
        {
            _filling = false;
        }
        UpdateButtons();
    }

    /// <summary>Enter or a double-click: go to the bookmark; open or close the folder.</summary>
    private void Activate()
    {
        if (SelectedAuto() is { Length: > 0 } auto)
        {
            if (AutoScanOf(auto).Length > 0) ScanChosen?.Invoke(AutoScanOf(auto));
            else if (RowOf(auto) is { } group) group.Collapsed = !group.Collapsed;
            return;
        }
        List<string> chosen = SelectedAll();
        if (chosen.Count != 1) return;
        if (_list.IsFolder(chosen[0]))
        {
            if (RowOf(chosen[0]) is { } row) row.Collapsed = !row.Collapsed;
        }
        else Chosen?.Invoke(chosen[0]);
    }

    private void KeepFolded(TreeItem item)
    {
        if (!IsInstanceValid(item) || Search.Trim().Length > 0) return;
        string id = item.GetMetadata(0).AsString();
        if (id.StartsWith(AutoGroupMark))
        {
            // One of the app's own groups: which of them stand open is kept with the layout, not with the bookmarks.
            if (item.Collapsed ? _openAutoGroups.Remove(AutoGroupOf(id)) : _openAutoGroups.Add(AutoGroupOf(id))) LayoutChanged?.Invoke();
            return;
        }
        if (_list.FindFolder(item.GetMetadata(0).AsString()) is not { } folder || folder.Folded == item.Collapsed) return;
        folder.Folded = item.Collapsed;
        ListChanged?.Invoke();
    }

    // ---- Dragging ---------------------------------------------------------------------

    private (string Data, string Words) BeginDrag(Vector2 at)
    {
        string under = IdAt(at);
        if (under.Length == 0 || IsAuto(under) || Search.Trim().Length > 0) return ("", "");
        // Dragging a row that is among those chosen takes all of them; any other row goes alone.
        List<string> chosen = SelectedAll();
        List<string> ids = chosen.Contains(under) ? chosen : new List<string> { under };
        int folders = ids.Count(_list.IsFolder), bookmarks = ids.Count - folders;
        string words = bookmarks > 0
            ? (bookmarks == 1 ? _list.Find(ids.First(i => !_list.IsFolder(i)))?.Name ?? "1 bookmark" : $"{bookmarks} bookmarks")
            : (folders == 1 ? _list.FindFolder(ids[0])?.Name ?? "1 folder" : $"{folders} folders");
        return (DragMark + string.Join(",", ids), words);
    }

    private void Drop(Vector2 at, string data)
    {
        if (!data.StartsWith(DragMark)) return;
        List<string> ids = data[DragMark.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        string target = IdAt(at);
        if (IsAuto(target)) return;
        int section = _tree.GetDropSectionAtPosition(at);
        LastDrop = $"onto '{target}', slice {section}";
        Later(() => DropOn(ids, target, section));
    }

    /// <summary>
    /// Put dragged rows where they were dropped: on or beside a row
    /// (<paramref name="section"/> is -1 for just above it, 0 for on it, 1
    /// for just below), or on the empty part of the list (no target).
    /// </summary>
    public bool DropOn(IReadOnlyList<string> ids, string target, int section)
    {
        List<string> bookmarks = ids.Where(id => _list.Find(id) != null).ToList();
        List<string> folders = ids.Where(_list.IsFolder).ToList();
        string before = _list.ToText();
        bool moved = false;
        if (bookmarks.Count > 0)
        {
            if (target.Length == 0) moved = _list.MoveTo(bookmarks, "");
            else if (_list.IsFolder(target))
            {
                moved = _list.MoveTo(bookmarks, target);
                if (_list.FindFolder(target) is { Folded: true } closed) closed.Folded = false;
            }
            else if (_list.Find(target) is { } onto)
            {
                string place = onto.Id;
                if (section > 0)
                {
                    // Just below a row: in front of the next one in the same folder that is not itself being dragged.
                    List<Bookmark> group = _list.In(onto.Folder).ToList();
                    int next = group.FindIndex(b => b.Id == onto.Id) + 1;
                    while (next < group.Count && bookmarks.Contains(group[next].Id)) next++;
                    place = next < group.Count ? group[next].Id : "";
                }
                moved = _list.MoveTo(bookmarks, onto.Folder, place);
            }
        }
        else if (folders.Count > 0)
        {
            // Folders keep to the top of the list: one dropped below the last folder goes to the end of the folders.
            string beside = _list.IsFolder(target) ? target : _list.Find(target)?.Folder ?? "";
            string place = beside;
            if (beside.Length > 0 && section > 0)
            {
                int next = _list.Folders.FindIndex(f => f.Id == beside) + 1;
                while (next < _list.Folders.Count && folders.Contains(_list.Folders[next].Id)) next++;
                place = next < _list.Folders.Count ? _list.Folders[next].Id : "";
            }
            if (folders.Contains(place)) return false;
            foreach (string folder in folders) moved |= _list.MoveFolder(folder, place);
        }
        if (!moved) return false;
        _history.Record(bookmarks.Count > 0 ? (bookmarks.Count == 1 ? "move a bookmark" : $"move {bookmarks.Count} bookmarks") : "move a folder", before);
        Changed("", bookmarks.Count > 0 ? bookmarks : folders);
        return true;
    }

    // ---- Resting the pointer: the bookmark's picture ----------------------------------

    private Control? TipAt(Vector2 at)
    {
        string id = IdAt(at);
        if (_list.Find(id) is not { } bookmark || PictureOf?.Invoke(id) is not { } picture) return null;
        VBoxContainer box = new();
        box.AddThemeConstantOverride("separation", 6);
        box.AddChild(new TextureRect
        {
            Texture = picture,
            CustomMinimumSize = new Vector2(280f, 210f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        });
        string? scan = ScanName?.Invoke(bookmark.Scan);
        string words = bookmark.Name + (scan != null ? "\n" + scan : "\nIts scan is no longer here.");
        if (bookmark.Note.Length > 0) words += "\n\n" + bookmark.Note;
        Label label = new() { Text = words, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(280f, 0f) };
        Bones.Ui.Look.FontSize(label, 14);
        box.AddChild(label);
        return box;
    }

    // ---- Menus ------------------------------------------------------------------------

    /// <summary>What the right-click menu offers for what is chosen now: each line's number, its words, and whether it can be picked.</summary>
    public List<(int Id, string Text, bool Available)> MenuNow()
    {
        List<string> bookmarks = SelectedBookmarks(), folders = SelectedFolders();
        List<(int, string, bool)> items = new();
        if (folders.Count == 1 && bookmarks.Count == 0)
        {
            string name = _list.FindFolder(folders[0])?.Name ?? "";
            items.Add((MenuTour, "Play as a tour", _list.In(folders[0]).Any()));
            items.Add((MenuFolderExport, "Save this folder to a file…", _list.In(folders[0]).Any()));
            items.Add((MenuAddHere, "Bookmark this view here", _canAdd));
            items.Add((MenuRename, "Rename the folder", true));
            items.Add((MenuSortFolder, "Sort this folder by", _list.In(folders[0]).Count() > 1));
            items.Add((MenuFolderKeep, "Remove the folder, keep its bookmarks", true));
            items.Add((MenuFolderAll, $"Remove '{name}' and its bookmarks", true));
        }
        else if (bookmarks.Count > 0)
        {
            bool one = bookmarks.Count == 1 && folders.Count == 0;
            items.Add((MenuGo, "Go to it", one));
            items.Add((MenuOpenInView, "Open into existing view", one && CanOpenInView));
            items.Add((MenuRename, "Rename", one));
            items.Add((MenuReplace, "Update to the view on show", one && _canAdd));
            items.Add((MenuDuplicate, bookmarks.Count == 1 ? "Make a copy" : $"Make copies of {bookmarks.Count}", true));
            items.Add((MenuNote, "Note…", one));
            items.Add((MenuColour, "Colour", true));
            items.Add((MenuKey, "Number key", one));
            items.Add((MenuMoveTop, "Move to", true));
            items.Add((MenuDelete, bookmarks.Count == 1 ? "Remove" : $"Remove {bookmarks.Count} bookmarks", true));
        }
        else
        {
            items.Add((MenuAddHere, "Bookmark this view", _canAdd));
            items.Add((MenuNewFolder, "New folder", true));
            items.Add((MenuSelectAll, "Choose every bookmark", _list.Bookmarks.Count > 0));
        }
        return items;
    }

    /// <summary>The tooltip of a line of the bookmarks' menus.</summary>
    private static string MenuTip(int id) => id switch
    {
        MenuGo => "Show this bookmark's scan as it was kept: its view, display and slice, and any view panels kept with it",
        MenuOpenInView => "Open this bookmark's scan in a view panel over the scan on show, seen as the bookmark keeps it, to compare the two (a bookmark of the scan on show opens it again in a panel). It needs a scan on show",
        MenuRename => "Give it another name: type it in the row and press Enter (F2)",
        MenuReplace => "Keep the view on show now in this bookmark, with the view panels open over it, in place of what it had",
        MenuDuplicate => "Make a copy of each chosen bookmark, beside it",
        MenuNote => "Write a note for this bookmark: it shows in its tooltip and is found by the search",
        MenuColour => "Give the chosen bookmarks a colour of their own in the list",
        MenuKey => "Give this bookmark a number key: Ctrl and the number goes to it from anywhere",
        MenuMoveTop => "Move the chosen bookmarks into a folder, or out of their folder",
        MenuDelete => "Remove the chosen bookmarks. The scans themselves are not touched (Delete)",
        MenuAddHere => "Keep the view on show as a new bookmark, with any view panels open over it",
        MenuTour => "Play this folder's bookmarks in order as a tour, in a strip over the view: each stop goes to its bookmark and shows its name and its note, with Back and Next (Page Up and Page Down) and the list of stops. A folder with no bookmark has nothing to play",
        MenuFolderExport => "Save this folder's bookmarks to a file, to give someone a tour: Bring in bookmarks from a file… on the Bookmarks panel's menu brings it in, folder and all, and Play as a tour plays it. A folder with no bookmark has nothing to save",
        MenuNewFolder => "Make a folder to keep bookmarks together",
        MenuSelectAll => "Choose every bookmark in the list",
        MenuFolderKeep => "Remove the folder; its bookmarks stay, at the end of the list",
        MenuFolderAll => "Remove the folder and every bookmark in it. The scans themselves are not touched",
        MenuSortFolder => "Put this folder's bookmarks in order",
        MenuSort => "Put every bookmark in order, folder by folder",
        MenuPictures => "Show a small picture of each bookmark's view in the list",
        MenuAutoGroups => "Show the groups the app makes by itself: your scans by source, rating and colour code",
        MenuImport => "Add bookmarks from a file saved by Bones, here or on another computer",
        MenuExport => "Save bookmarks to a file, to keep or to give to someone else",
        MenuUndo => "Take back the last change to the bookmarks",
        MenuRedo => "Make the change taken back again",
        MenuMoveNew => "Make a new folder and move the chosen bookmarks into it",
        _ => "",
    };

    private void OpenMenu(Vector2 windowPosition)
    {
        List<string> bookmarks = SelectedBookmarks(), folders = SelectedFolders();
        _menuFolder = folders.Count == 1 && bookmarks.Count == 0 ? folders[0] : "";
        _menu.Clear(false);
        foreach ((int id, string text, bool available) in MenuNow())
        {
            if (id is MenuDelete or MenuFolderKeep) _menu.AddSeparator();
            switch (id)
            {
                case MenuColour:
                    _colourMenu.Clear(false);
                    _colourMenu.AddItem("None", MenuColour);
                    Bones.Ui.Tips.Line(_colourMenu, MenuColour, "No colour of its own in the list");
                    for (int i = 0; i < Palette.Length; i++)
                    {
                        _colourMenu.AddIconItem(Swatch(new Color(Palette[i].Hex)), Palette[i].Name, MenuColour + 1 + i);
                        Bones.Ui.Tips.Line(_colourMenu, MenuColour + 1 + i, $"Show the chosen bookmarks in {Palette[i].Name.ToLowerInvariant()} in the list");
                    }
                    _colourMenu.AddItem("Other…", MenuColourOther);
                    Bones.Ui.Tips.Line(_colourMenu, MenuColourOther, "Open the colour palette to choose any colour at all for the chosen bookmarks");
                    _menu.AddSubmenuNodeItem(text, _colourMenu, id);
                    break;
                case MenuKey:
                    _keyMenu.Clear(false);
                    int has = bookmarks.Count == 1 ? _list.Find(bookmarks[0])?.Key ?? 0 : 0;
                    _keyMenu.AddRadioCheckItem("None", MenuKey);
                    _keyMenu.SetItemChecked(0, has == 0);
                    Bones.Ui.Tips.Line(_keyMenu, MenuKey, "No number key");
                    for (int k = 1; k <= BookmarkList.Keys; k++)
                    {
                        string owner = _list.ByKey(k) is { } other && other.Id != bookmarks.FirstOrDefault() ? $"   (now: {other.Name})" : "";
                        _keyMenu.AddRadioCheckItem($"Ctrl+{k}{owner}", MenuKey + k);
                        _keyMenu.SetItemChecked(k, has == k);
                        Bones.Ui.Tips.Line(_keyMenu, MenuKey + k, owner.Length > 0 ? $"Ctrl+{k} goes to this bookmark from now on, in place of the one it goes to now" : $"Ctrl+{k} goes to this bookmark from anywhere");
                    }
                    _menu.AddSubmenuNodeItem(text, _keyMenu, id);
                    break;
                case MenuMoveTop:
                    _moveMenu.Clear(false);
                    _menuFolders.Clear();
                    _moveMenu.AddItem("No folder (the end of the list)", MenuMoveTop);
                    Bones.Ui.Tips.Line(_moveMenu, MenuMoveTop, "Take the chosen bookmarks out of their folder, to the end of the list");
                    foreach (BookmarkFolder folder in _list.Folders)
                    {
                        _moveMenu.AddItem(folder.Name, MenuMoveFolder + _menuFolders.Count);
                        Bones.Ui.Tips.Line(_moveMenu, MenuMoveFolder + _menuFolders.Count, $"Move the chosen bookmarks into the folder \"{folder.Name}\"");
                        _menuFolders.Add(folder.Id);
                    }
                    _moveMenu.AddSeparator();
                    _moveMenu.AddItem("A new folder", MenuMoveNew);
                    Bones.Ui.Tips.Line(_moveMenu, MenuMoveNew, MenuTip(MenuMoveNew));
                    _menu.AddSubmenuNodeItem(text, _moveMenu, id);
                    break;
                case MenuSortFolder:
                    FillSortMenu(_sortFolderMenu, MenuSortFolder);
                    _menu.AddSubmenuNodeItem(text, _sortFolderMenu, id);
                    break;
                default:
                    _menu.AddItem(text, id);
                    break;
            }
            _menu.SetItemDisabled(_menu.GetItemIndex(id), !available);
            Bones.Ui.Tips.Line(_menu, id, MenuTip(id));
        }
        if (!IsInsideTree()) return;
        Vector2 onScreen = GetScreenPosition() + (windowPosition - GlobalPosition);
        _menu.Position = new Vector2I((int)onScreen.X, (int)onScreen.Y);
        _menu.ResetSize();
        _menu.Popup();
    }

    private static void FillSortMenu(PopupMenu menu, int first)
    {
        menu.Clear(false);
        menu.AddItem("Name, A to Z", first + (int)BookmarkOrder.Name);
        menu.AddItem("Bone, A to Z", first + (int)BookmarkOrder.Bone);
        menu.AddItem("Newest first", first + (int)BookmarkOrder.NewestFirst);
        menu.AddItem("Most recently used first", first + (int)BookmarkOrder.RecentlyUsed);
        Bones.Ui.Tips.Line(menu, first + (int)BookmarkOrder.Name, "In order of their names, A to Z");
        Bones.Ui.Tips.Line(menu, first + (int)BookmarkOrder.Bone, "In order of their bones' names, A to Z");
        Bones.Ui.Tips.Line(menu, first + (int)BookmarkOrder.NewestFirst, "The ones made last first");
        Bones.Ui.Tips.Line(menu, first + (int)BookmarkOrder.RecentlyUsed, "The ones gone to last first");
    }

    /// <summary>Open the menu under "More" at a place on the screen (⋯ in the Bookmarks panel's heading, D-188).</summary>
    public void OpenMoreMenu(Vector2 onScreen)
    {
        FillMoreMenu();
        PopupMenu menu = _more.GetPopup();
        menu.Position = new Vector2I((int)onScreen.X, (int)onScreen.Y);
        menu.ResetSize();
        menu.Popup();
    }

    public void CloseMoreMenu() => _more.GetPopup().Hide();

    /// <summary>True while the menu under "More" is open.</summary>
    public bool MoreMenuOpen => _more.GetPopup().Visible;

    private void FillMoreMenu()
    {
        PopupMenu menu = _more.GetPopup();
        menu.Clear(false);
        menu.AddItem("New folder", MenuNewFolder);
        FillSortMenu(_sortMenu, MenuSort);
        menu.AddSubmenuNodeItem("Sort everything by", _sortMenu, MenuSort);
        menu.SetItemDisabled(menu.GetItemIndex(MenuSort), _list.Bookmarks.Count < 2);
        menu.AddCheckItem("Pictures in the list", MenuPictures);
        menu.SetItemChecked(menu.GetItemIndex(MenuPictures), _showPictures);
        menu.AddCheckItem("Groups made for you", MenuAutoGroups);
        menu.SetItemChecked(menu.GetItemIndex(MenuAutoGroups), _showAutoGroups);
        menu.AddSeparator();
        menu.AddItem("Bring in bookmarks from a file…", MenuImport);
        int chosen = SelectedBookmarks().Count;
        menu.AddItem(chosen > 0 ? $"Save the {chosen} chosen to a file…" : "Save all bookmarks to a file…", MenuExport);
        menu.SetItemDisabled(menu.GetItemIndex(MenuExport), _list.Bookmarks.Count == 0);
        menu.AddSeparator();
        menu.AddItem(_history.CanUndo ? $"Undo: {_history.UndoWhat}" : "Undo", MenuUndo);
        menu.SetItemDisabled(menu.GetItemIndex(MenuUndo), !_history.CanUndo);
        menu.AddItem(_history.CanRedo ? $"Redo: {_history.RedoWhat}" : "Redo", MenuRedo);
        menu.SetItemDisabled(menu.GetItemIndex(MenuRedo), !_history.CanRedo);
        foreach (int id in new[] { MenuNewFolder, MenuSort, MenuPictures, MenuAutoGroups, MenuImport, MenuExport, MenuUndo, MenuRedo }) Bones.Ui.Tips.Line(menu, id, MenuTip(id));
    }

    private static ImageTexture Swatch(Color colour)
    {
        Image image = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        image.Fill(colour);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Carry out one of the menus' choices on what is chosen in the list.</summary>
    public void MenuAction(int action)
    {
        List<string> bookmarks = SelectedBookmarks(), folders = SelectedFolders();
        string folder = _menuFolder.Length > 0 ? _menuFolder : folders.Count == 1 && bookmarks.Count == 0 ? folders[0] : "";
        switch (action)
        {
            case MenuGo:
                if (bookmarks.Count == 1) Chosen?.Invoke(bookmarks[0]);
                break;
            case MenuOpenInView:
                if (bookmarks.Count == 1) OpenInViewWanted?.Invoke(bookmarks[0]);
                break;
            case MenuRename: BeginRename(); break;
            case MenuReplace: ReplaceSelected(); break;
            case MenuDuplicate: DuplicateSelected(); break;
            case MenuNote:
                if (bookmarks.Count == 1) AskNote(bookmarks[0]);
                break;
            case MenuDelete: DeleteSelected(); break;
            case MenuNewFolder:
                NewFolder();
                Later(BeginRename);
                break;
            case MenuAddHere: AddCurrent(folder); break;
            case MenuTour:
                if (folder.Length > 0) TourWanted?.Invoke(folder);
                break;
            case MenuFolderKeep: DeleteSelected(); break;
            case MenuFolderAll: DeleteFolderAndContents(folder); break;
            case MenuSelectAll: SelectEverything(); break;
            case MenuPictures:
                ShowPictures = !ShowPictures;
                LayoutChanged?.Invoke();
                break;
            case MenuAutoGroups:
                ShowAutoGroups = !ShowAutoGroups;
                LayoutChanged?.Invoke();
                break;
            case MenuImport: AskFile(saves: false); break;
            case MenuExport: AskFile(saves: true); break;
            case MenuFolderExport:
                if (folder.Length > 0) AskFile(saves: true, folder);
                break;
            case MenuUndo: Undo(); break;
            case MenuRedo: Redo(); break;
            case MenuMoveTop: MoveSelectedTo(""); break;
            case MenuMoveNew:
                NewFolder(withChosen: true);
                Later(BeginRename);
                break;
            case >= MenuSortFolder and < MenuSortFolder + 4: SortFolder(folder, (BookmarkOrder)(action - MenuSortFolder)); break;
            case >= MenuSort and < MenuSort + 4: SortAll((BookmarkOrder)(action - MenuSort)); break;
            case >= MenuMoveFolder and < MenuSort:
                if (action - MenuMoveFolder < _menuFolders.Count) MoveSelectedTo(_menuFolders[action - MenuMoveFolder]);
                break;
            case >= MenuKey and <= MenuKey + BookmarkList.Keys: SetKeySelected(action - MenuKey); break;
            case MenuColour: SetColourSelected(""); break;
            case MenuColourOther: ColourList.AskOther?.Invoke(new Color(Palette[0].Hex), hex => SetColourSelected(hex)); break;
            case > MenuColour and <= MenuColour + ColourList.Most when action - MenuColour - 1 < Palette.Length: SetColourSelected(Palette[action - MenuColour - 1].Hex); break;
        }
    }

    // ---- Small windows: a note, and choosing a file -------------------------------------

    private void AskNote(string id)
    {
        if (_list.Find(id) is not { } bookmark) return;
        if (_noteDialog == null)
        {
            _noteDialog = new AcceptDialog { Unresizable = false, Title = "Note", OkButtonText = "Keep", Size = new Vector2I(520, 320) };
            _noteDialog.AddCancelButton("Cancel");
            _noteText = new TextEdit
            {
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                CustomMinimumSize = new Vector2(480f, 200f),
                PlaceholderText = "What to look at here, or why you kept this view",
                TooltipText = Bones.Ui.Tips.Text("A note of your own for this bookmark. It shows when the pointer rests on the bookmark, and the search looks in it"),
            };
            _noteDialog.AddChild(_noteText);
            _noteDialog.Confirmed += () => SetNoteFor(_noteFor, _noteText.Text);
            AddChild(_noteDialog);
        }
        _noteFor = id;
        _noteDialog.Title = "Note: " + bookmark.Name;
        _noteText!.Text = bookmark.Note;
        _noteDialog.PopupCentered();
        _noteText.GrabFocus();
    }

    /// <summary>The folder Save this folder to a file… is saving; empty for the bookmarks chosen (or all).</summary>
    private string _fileDialogFolder = "";

    private void AskFile(bool saves, string folder = "")
    {
        if (_fileDialog == null)
        {
            _fileDialog = new FileDialog
            {
                Unresizable = false,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.json ; Bones bookmarks (JSON)" },
                Size = new Vector2I(900, 600),
            };
            _fileDialog.FileSelected += path =>
            {
                string file = path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? path : path + ".json";
                if (_fileDialogSaves && _fileDialogFolder.Length > 0) ExportFolderTo(_fileDialogFolder, file);
                else if (_fileDialogSaves) ExportTo(file);
                else ImportFrom(path);
            };
            AddChild(_fileDialog);
        }
        _fileDialogSaves = saves;
        _fileDialogFolder = saves ? folder : "";
        string folderName = _list.FindFolder(_fileDialogFolder)?.Name ?? "";
        _fileDialog.FileMode = saves ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile;
        _fileDialog.Title = !saves ? "Bring in bookmarks from a file" : folderName.Length > 0 ? $"Save the folder \"{folderName}\" to a file" : "Save bookmarks to a file";
        if (saves) _fileDialog.CurrentFile = folderName.Length > 0 ? FolderFileName(folderName) : "bones-bookmarks.json";
        _fileDialog.PopupCentered();
    }
}
