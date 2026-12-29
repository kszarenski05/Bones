// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Bones.Core;

/// <summary>A view of a scan to come back to: which scan, and how it was being looked at.</summary>
public sealed class Bookmark
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>The scan's id.</summary>
    public string Scan { get; set; } = "";
    /// <summary>The view's orientation as a quaternion: x, y, z, w.</summary>
    public double[] Orientation { get; set; } = { 0, 0, 0, 1 };
    /// <summary>How far the eye is from the centre of the view, in the model's units.</summary>
    public double Distance { get; set; }
    /// <summary>The point the view is centred on, in the model's coordinates.</summary>
    public double[] Centre { get; set; } = { 0, 0, 0 };

    /// <summary>The id of the folder it is kept in; empty when it is not in a folder.</summary>
    public string Folder { get; set; } = "";
    /// <summary>A note of the person's own: what to look at here, or why it was kept.</summary>
    public string Note { get; set; } = "";
    /// <summary>A colour to tell it by, as "#rrggbb"; empty for none.</summary>
    public string Colour { get; set; } = "";
    /// <summary>The number key (1 to 9) that goes straight to it, with Ctrl; 0 for none.</summary>
    public int Key { get; set; }
    /// <summary>When it was made, as a date and time in UTC; empty for bookmarks made before this was kept.</summary>
    public string Created { get; set; } = "";
    /// <summary>When it was last gone to, as a date and time in UTC; empty if never.</summary>
    public string Used { get; set; } = "";
    /// <summary>
    /// How the surface was drawn when the view was kept: one of
    /// <see cref="BookmarkSurface"/>'s words. Empty for a bookmark made before
    /// this was kept; going to such a one leaves the surface as it is.
    /// </summary>
    public string Surface { get; set; } = "";
    /// <summary>
    /// The section that was on when the view was kept: a plane through the
    /// scan as <see cref="SectionPlane.ToWord"/> writes it. Empty when there
    /// was none, and for every bookmark made before sections were kept.
    /// </summary>
    public string Section { get; set; } = "";
    /// <summary>
    /// The view panels that were open over the view when it was kept (VP-4):
    /// going to the bookmark opens them in place of those open. Empty when
    /// none were open, and for every bookmark made before panels were kept:
    /// going to such a one leaves the panels that are open as they are.
    /// </summary>
    public List<KeptPanel> Panels { get; set; } = new();

    public Bookmark Copy() => new()
    {
        Id = Id, Name = Name, Scan = Scan, Orientation = (double[])Orientation.Clone(), Distance = Distance, Centre = (double[])Centre.Clone(),
        Folder = Folder, Note = Note, Colour = Colour, Key = Key, Created = Created, Used = Used, Surface = Surface, Section = Section,
        Panels = (Panels ?? new List<KeptPanel>()).Where(p => p != null).Select(p => p.Copy()).ToList(),
    };
}

/// <summary>
/// A view panel as a bookmark or the window's layout keeps it (VP-4; 
/// answer 3 of 2026-12-02, D-221): which scan it shows, how it looks
/// at it, its name, whether it turns with the main view, whether it shows
/// the marks and measurements, its own display, and where it sits over the
/// model view. Its words are written into files, so they do not change.
/// </summary>
public sealed class KeptPanel
{
    /// <summary>Another scan's id, for a panel that shows it beside the scan in the main view, to compare the two (Open into existing view); empty for a panel of the main view's own scan.</summary>
    public string Scan { get; set; } = "";
    /// <summary>Its name on its strip.</summary>
    public string Name { get; set; } = "";
    /// <summary>True when the name is the person's own: choosing a side for the panel then keeps it.</summary>
    public bool Named { get; set; }
    /// <summary>Its eye's turning, as a quaternion: x, y, z, w.</summary>
    public double[] Orientation { get; set; } = { 0, 0, 0, 1 };
    /// <summary>How far its eye is from the centre of its view, in its scan's units; 0 for a panel of another scan kept while that scan was still being read, which opens at the scan's starting view.</summary>
    public double Distance { get; set; }
    /// <summary>The point in the centre of its view, in its scan's coordinates.</summary>
    public double[] Centre { get; set; } = { 0, 0, 0 };
    /// <summary>It turns with the main view.</summary>
    public bool Linked { get; set; }
    /// <summary>For a panel that turns with the main view: its turning relative to the main view's (the panel's is the main view's times this), so that it keeps the side it looks from.</summary>
    public double[] Relation { get; set; } = { 0, 0, 0, 1 };
    /// <summary>It shows the marks and measurements (on as a panel opens).</summary>
    public bool Marks { get; set; } = true;
    /// <summary>It has a display of its own (VP-3c). Otherwise it draws its scan as the main view does, and the surface, relief and map below are empty.</summary>
    public bool OwnDisplay { get; set; }
    /// <summary>Its own surface: one of <see cref="BookmarkSurface"/>'s words.</summary>
    public string Surface { get; set; } = "";
    /// <summary>Its own relief: one of <see cref="KeptPanels.ReliefWords"/>.</summary>
    public string Relief { get; set; } = "";
    /// <summary>Its own colour map: one of <see cref="KeptPanels.MapWords"/>.</summary>
    public string Map { get; set; } = "";
    /// <summary>Where it sits over the model view, as shares of the view's width and height: left, top, width and height, each from 0 to 1, so that it keeps its place in a window of another size.</summary>
    public double[] Place { get; set; } = (double[])KeptPanels.StartingPlace.Clone();
    /// <summary>It was the panel in use (in front of the others) when it was kept.</summary>
    public bool InUse { get; set; }

    public KeptPanel Copy() => new()
    {
        Scan = Scan, Name = Name, Named = Named, Orientation = Clone(Orientation, 0, 0, 0, 1), Distance = Distance, Centre = Clone(Centre, 0, 0, 0),
        Linked = Linked, Relation = Clone(Relation, 0, 0, 0, 1), Marks = Marks, OwnDisplay = OwnDisplay, Surface = Surface, Relief = Relief, Map = Map,
        Place = Clone(Place, KeptPanels.StartingPlace), InUse = InUse,
    };

    /// <summary>A copy of some numbers; those given when there are none (a file may hold none where numbers belong).</summary>
    private static double[] Clone(double[]? numbers, params double[] otherwise) => (double[])(numbers ?? otherwise).Clone();
}

/// <summary>Keeping view panels (VP-4): with a bookmark, and with the window's layout between runs.</summary>
public static class KeptPanels
{
    /// <summary>The most that are kept: as many as Preferences may allow open at once (P1-prefs: from 1 to 12).</summary>
    public const int Most = 12;
    /// <summary>The words for a panel's own relief and colour map, in the order of the panel's menu. They are written into files, so they do not change.</summary>
    public static readonly string[] ReliefWords = { "off", "soft", "strong" };
    public static readonly string[] MapWords = { "none", "curvature", "thickness" };
    /// <summary>A place for a panel whose kept place cannot be used: the lower left of the view.</summary>
    public static readonly double[] StartingPlace = { 0.02, 0.6, 0.3, 0.35 };
    /// <summary>The smallest share of the view a kept panel is given across or down.</summary>
    public const double SmallestShare = 0.05;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static bool Finite(double[]? numbers, int length) => numbers != null && numbers.Length == length && numbers.All(double.IsFinite);

    /// <summary>A quaternion as kept: of length one, or no turning at all when it cannot be used.</summary>
    private static double[] Turning(double[]? q)
    {
        if (!Finite(q, 4)) return new double[] { 0, 0, 0, 1 };
        double length = Math.Sqrt(q!.Sum(x => x * x));
        return length < 1e-9 ? new double[] { 0, 0, 0, 1 } : q!.Select(x => x / length).ToArray();
    }

    /// <summary>A place as kept: inside the view, no smaller than <see cref="SmallestShare"/>; the starting place when it cannot be used.</summary>
    private static double[] Inside(double[]? place)
    {
        if (!Finite(place, 4)) return (double[])StartingPlace.Clone();
        double width = Math.Clamp(place![2], SmallestShare, 1), height = Math.Clamp(place[3], SmallestShare, 1);
        return new[] { Math.Clamp(place[0], 0, 1 - width), Math.Clamp(place[1], 0, 1 - height), width, height };
    }

    /// <summary>
    /// Panels as they are kept: those that cannot be used (no turning, no
    /// centre) are left out; a word not known (a file from a later version)
    /// goes back to the panel's own default; a place outside the view comes
    /// back inside it; one panel at most is the one in use (the last); and at
    /// most <see cref="Most"/>. The panels given are not changed.
    /// </summary>
    public static List<KeptPanel> Kept(IEnumerable<KeptPanel?>? panels)
    {
        List<KeptPanel> kept = new();
        if (panels == null) return kept;
        foreach (KeptPanel? panel in panels)
        {
            if (panel == null || !Finite(panel.Orientation, 4) || !Finite(panel.Centre, 3)) continue;
            KeptPanel one = panel.Copy();
            one.Scan = (one.Scan ?? "").Trim();
            one.Name = string.IsNullOrWhiteSpace(one.Name) ? "View" : one.Name.Trim();
            one.Orientation = Turning(one.Orientation);
            one.Relation = Turning(one.Relation);
            if (!double.IsFinite(one.Distance) || one.Distance < 0) one.Distance = 0;
            if (one.OwnDisplay)
            {
                one.Surface = BookmarkSurface.Kept(one.Surface) is { Length: > 0 } surface ? surface : BookmarkSurface.AsScanned;
                one.Relief = ReliefWords.Contains(one.Relief) ? one.Relief : ReliefWords[1];
                one.Map = MapWords.Contains(one.Map) ? one.Map : MapWords[0];
            }
            else
            {
                one.Surface = one.Relief = one.Map = "";
            }
            one.Place = Inside(one.Place);
            kept.Add(one);
            if (kept.Count == Most) break;
        }
        int inUse = kept.FindLastIndex(p => p.InUse);
        for (int i = 0; i < kept.Count; i++) kept[i].InUse = i == inUse;
        return kept;
    }

    /// <summary>Panels as one line of text, for the window's layout.</summary>
    public static string ToText(IEnumerable<KeptPanel> panels) => JsonSerializer.Serialize(Kept(panels), Options);

    /// <summary>Panels from a line of text written by <see cref="ToText"/>; none when it is empty or cannot be read.</summary>
    public static List<KeptPanel> FromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<KeptPanel>();
        try
        {
            return Kept(JsonSerializer.Deserialize<List<KeptPanel?>>(text, Options));
        }
        catch (JsonException)
        {
            return new List<KeptPanel>();
        }
    }

    /// <summary>Two lists of kept panels that would open the same panels, to within what the eye could tell.</summary>
    public static bool Same(IReadOnlyList<KeptPanel>? a, IReadOnlyList<KeptPanel>? b)
    {
        a ??= Array.Empty<KeptPanel>();
        b ??= Array.Empty<KeptPanel>();
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            KeptPanel x = a[i], y = b[i];
            if (x.Scan != y.Scan || x.Name != y.Name || x.Named != y.Named || x.Linked != y.Linked || x.Marks != y.Marks || x.OwnDisplay != y.OwnDisplay
                || x.Surface != y.Surface || x.Relief != y.Relief || x.Map != y.Map || x.InUse != y.InUse) return false;
            double scale = Math.Max(Math.Abs(x.Distance), 1e-9) * 1e-4;
            if (Math.Abs(x.Distance - y.Distance) > scale) return false;
            if (!Finite(x.Centre, 3) || !Finite(y.Centre, 3) || Enumerable.Range(0, 3).Any(k => Math.Abs(x.Centre[k] - y.Centre[k]) > scale)) return false;
            if (!SameTurning(x.Orientation, y.Orientation) || (x.Linked && !SameTurning(x.Relation, y.Relation))) return false;
            if (!Finite(x.Place, 4) || !Finite(y.Place, 4) || Enumerable.Range(0, 4).Any(k => Math.Abs(x.Place[k] - y.Place[k]) > 1e-4)) return false;
        }
        return true;
    }

    /// <summary>A turn and its negative are the same turn.</summary>
    private static bool SameTurning(double[] p, double[] q)
    {
        if (!Finite(p, 4) || !Finite(q, 4)) return false;
        double dot = 0;
        for (int i = 0; i < 4; i++) dot += p[i] * q[i];
        return Math.Abs(Math.Abs(dot) - 1.0) < 1e-6;
    }
}

/// <summary>The words a bookmark uses for how the surface is drawn. They are written into bookmark files, so they do not change.</summary>
public static class BookmarkSurface
{
    public const string AsScanned = "scanned", PlainBone = "plain", SeeThrough = "see-through";

    public static bool IsKnown(string? word) => word is AsScanned or PlainBone or SeeThrough;

    /// <summary>The word as it is kept: itself when known, otherwise empty (a file from a later version may hold a word this one does not know).</summary>
    public static string Kept(string? word) => IsKnown(word) ? word! : "";
}

/// <summary>A named group of bookmarks.</summary>
public sealed class BookmarkFolder
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Shown closed in the list.</summary>
    public bool Folded { get; set; }
}

/// <summary>The orders a list or a folder can be put into.</summary>
public enum BookmarkOrder { Name, Bone, NewestFirst, RecentlyUsed }

/// <summary>What bringing in bookmarks from a file did.</summary>
public sealed record BookmarkImport(int Added, int AlreadyHere, int Folders, string Problem)
{
    public bool Ok => Problem.Length == 0;
}

/// <summary>
/// A person's bookmarks, in the order they keep them, with the folders they
/// are grouped in. Kept on their own computer. In the list, folders come
/// first, each with its bookmarks, then the bookmarks that are in no folder.
/// </summary>
public sealed class BookmarkList
{
    /// <summary>The layout of the file: 2 since folders, notes, colours and keys were added. A file with no number is the first layout and reads the same.</summary>
    public int Version { get; set; } = 2;
    /// <summary>The number the next new bookmark takes. It only ever goes up, so an id is never used twice and a picture never ends up with the wrong bookmark.</summary>
    public int Next { get; set; } = 1;
    public List<BookmarkFolder> Folders { get; set; } = new();
    public List<Bookmark> Bookmarks { get; set; } = new();

    public const int Keys = 9;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ---- Reading and writing ------------------------------------------------------

    /// <summary>
    /// Read a list from a file. A missing file is an empty list. A damaged
    /// one is an empty list and a reason; the damaged file is first copied
    /// aside (same name with ".damaged" added), so that saving the new list
    /// does not destroy what might still be mended by hand.
    /// </summary>
    public static BookmarkList Load(string path, out string problem)
    {
        problem = "";
        if (path.Length == 0 || !File.Exists(path)) return new BookmarkList();
        try
        {
            return FromText(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            problem = "The bookmarks could not be read: " + e.Message;
            try
            {
                File.Copy(path, path + ".damaged", overwrite: true);
                problem += $" The file was copied to {Path.GetFileName(path)}.damaged before starting a new list.";
            }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { }
            return new BookmarkList();
        }
    }

    public void Save(string path)
    {
        if (path.Length == 0) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".writing";
        File.WriteAllText(temporary, ToText());
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>A scan's id has changed (one of the person's own scans was renamed): its bookmarks go with it, and so do the view panels bookmarks keep of it. Returns how many bookmarks changed.</summary>
    public int RenameScan(string oldId, string newId)
    {
        if (oldId == newId) return 0;
        int moved = 0;
        foreach (Bookmark bookmark in Bookmarks)
        {
            bool changed = false;
            if (bookmark.Scan == oldId)
            {
                bookmark.Scan = newId;
                changed = true;
            }
            foreach (KeptPanel panel in bookmark.Panels.Where(p => p.Scan == oldId))
            {
                panel.Scan = newId;
                changed = true;
            }
            if (changed) moved++;
        }
        return moved;
    }

    /// <summary>The whole list as text, as it is kept in the file.</summary>
    public string ToText() => JsonSerializer.Serialize(this, Options).Replace("\r\n", "\n") + "\n";

    /// <summary>A list from its text. Entries that cannot be used are left out, and anything pointing at a folder that is not there is put right.</summary>
    public static BookmarkList FromText(string text)
    {
        BookmarkList list = JsonSerializer.Deserialize<BookmarkList>(text, Options) ?? new BookmarkList();
        list.Folders ??= new();
        list.Bookmarks ??= new();
        list.Version = 2;
        if (list.Next < 1) list.Next = 1;
        list.Folders.RemoveAll(f => f == null || string.IsNullOrEmpty(f.Id));
        list.Folders = list.Folders.GroupBy(f => f.Id).Select(g => g.First()).ToList();
        foreach (BookmarkFolder folder in list.Folders) folder.Name = string.IsNullOrWhiteSpace(folder.Name) ? "Folder" : folder.Name.Trim();
        list.Bookmarks.RemoveAll(b => b == null || string.IsNullOrEmpty(b.Id) || string.IsNullOrEmpty(b.Scan) || b.Orientation is not { Length: 4 } || b.Centre is not { Length: 3 });
        list.Bookmarks = list.Bookmarks.GroupBy(b => b.Id).Select(g => g.First()).ToList();
        HashSet<int> keys = new();
        foreach (Bookmark bookmark in list.Bookmarks)
        {
            bookmark.Name ??= "";
            bookmark.Note ??= "";
            bookmark.Colour ??= "";
            bookmark.Created ??= "";
            bookmark.Used ??= "";
            bookmark.Surface = BookmarkSurface.Kept(bookmark.Surface);
            bookmark.Section = SectionPlane.Kept(bookmark.Section);
            // Its view panels (VP-4): none in a file from before they were kept; those that cannot be used are left out.
            bookmark.Panels = KeptPanels.Kept(bookmark.Panels);
            if (bookmark.Folder == null || list.Folders.All(f => f.Id != bookmark.Folder)) bookmark.Folder = "";
            if (bookmark.Key < 1 || bookmark.Key > Keys || !keys.Add(bookmark.Key)) bookmark.Key = 0;
        }
        return list;
    }

    /// <summary>Put this list back to what a text holds: for undo.</summary>
    public void Restore(string text)
    {
        BookmarkList other = FromText(text);
        Folders = other.Folders;
        Bookmarks = other.Bookmarks;
        Next = Math.Max(Next, other.Next);
    }

    // ---- Finding ------------------------------------------------------------------

    public Bookmark? Find(string id) => Bookmarks.FirstOrDefault(b => b.Id == id);
    public BookmarkFolder? FindFolder(string id) => Folders.FirstOrDefault(f => f.Id == id);
    public bool IsFolder(string id) => id.Length > 0 && Folders.Any(f => f.Id == id);
    public IEnumerable<Bookmark> In(string folder) => Bookmarks.Where(b => b.Folder == folder);
    public Bookmark? ByKey(int key) => key >= 1 && key <= Keys ? Bookmarks.FirstOrDefault(b => b.Key == key) : null;

    /// <summary>Every bookmark in the order the list shows them: folder by folder, then those in no folder.</summary>
    public IEnumerable<Bookmark> InOrder() => Folders.SelectMany(f => In(f.Id)).Concat(In(""));

    /// <summary>The bookmark after (or before) one, in the order shown, going round at the ends. With no starting point, the first (or last).</summary>
    public Bookmark? Neighbour(string id, bool forward)
    {
        List<Bookmark> order = InOrder().ToList();
        if (order.Count == 0) return null;
        int at = order.FindIndex(b => b.Id == id);
        if (at < 0) return forward ? order[0] : order[^1];
        return order[((at + (forward ? 1 : -1)) % order.Count + order.Count) % order.Count];
    }

    /// <summary>
    /// Does a bookmark answer a search? Every word typed must be found in
    /// its name, its note, its folder's name or what its scan is called.
    /// </summary>
    public bool Matches(Bookmark bookmark, string search, Func<string, string?>? scanName = null)
    {
        string[] words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return true;
        string hay = string.Join("\n", bookmark.Name, bookmark.Note, FindFolder(bookmark.Folder)?.Name ?? "", scanName?.Invoke(bookmark.Scan) ?? "");
        return words.All(w => hay.Contains(w, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Bookmarks ----------------------------------------------------------------

    /// <summary>A name for a new bookmark of a bone: the bone's name, numbered if that name is taken.</summary>
    public string NameFor(string boneName)
    {
        string stem = boneName.Trim().Length > 0 ? boneName.Trim() : "Bookmark";
        if (Bookmarks.All(b => b.Name != stem)) return stem;
        for (int n = 2; ; n++)
            if (Bookmarks.All(b => b.Name != $"{stem} {n}")) return $"{stem} {n}";
    }

    private static string NewId(string letter, IEnumerable<string> taken)
    {
        HashSet<string> used = new(taken);
        int n = 1;
        while (used.Contains(letter + n)) n++;
        return letter + n;
    }

    private string NewBookmarkId()
    {
        int n = Math.Max(Next, 1);
        while (Bookmarks.Any(b => b.Id == "b" + n)) n++;
        Next = n + 1;
        return "b" + n;
    }

    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    /// <summary>Add a bookmark at the end of the list (or of a folder) and give it an id of its own. It keeps the view panels given (VP-4), if any.</summary>
    public Bookmark Add(string name, string scan, double[] orientation, double distance, double[] centre, string folder = "", string surface = "", string section = "",
        IEnumerable<KeptPanel>? panels = null)
    {
        Bookmark bookmark = new()
        {
            Id = NewBookmarkId(), Name = name, Scan = scan, Orientation = orientation, Distance = distance, Centre = centre,
            Folder = IsFolder(folder) ? folder : "", Created = Now(), Surface = BookmarkSurface.Kept(surface), Section = SectionPlane.Kept(section),
            Panels = KeptPanels.Kept(panels),
        };
        Bookmarks.Add(bookmark);
        return bookmark;
    }

    public bool Remove(string id) => Remove(new[] { id }) > 0;

    /// <summary>Delete several bookmarks. Returns how many went.</summary>
    public int Remove(IEnumerable<string> ids)
    {
        HashSet<string> going = new(ids);
        return Bookmarks.RemoveAll(b => going.Contains(b.Id));
    }

    /// <summary>Give a bookmark a new name. An empty name is not taken.</summary>
    public bool Rename(string id, string name)
    {
        if (Find(id) is not { } bookmark || name.Trim().Length == 0) return false;
        bookmark.Name = name.Trim();
        return true;
    }

    /// <summary>
    /// Make a bookmark point at another view (and scan), keeping its name,
    /// place, note, colour and key. It takes the way the surface is drawn
    /// with the view, any section and the view panels open (VP-4); when none
    /// is given, it keeps none.
    /// </summary>
    public bool Replace(string id, string scan, double[] orientation, double distance, double[] centre, string surface = "", string section = "",
        IEnumerable<KeptPanel>? panels = null)
    {
        if (Find(id) is not { } bookmark || scan.Length == 0 || orientation.Length != 4 || centre.Length != 3) return false;
        bookmark.Scan = scan;
        bookmark.Orientation = orientation;
        bookmark.Distance = distance;
        bookmark.Centre = centre;
        bookmark.Surface = BookmarkSurface.Kept(surface);
        bookmark.Section = SectionPlane.Kept(section);
        bookmark.Panels = KeptPanels.Kept(panels);
        return true;
    }

    /// <summary>A second copy of a bookmark, placed straight after it, under a name that says so. The key stays with the first.</summary>
    public Bookmark? Duplicate(string id)
    {
        int at = Bookmarks.FindIndex(b => b.Id == id);
        if (at < 0) return null;
        Bookmark copy = Bookmarks[at].Copy();
        copy.Id = NewBookmarkId();
        copy.Key = 0;
        copy.Created = Now();
        copy.Used = "";
        string stem = Bookmarks[at].Name + " copy";
        copy.Name = stem;
        for (int n = 2; Bookmarks.Any(b => b.Name == copy.Name); n++) copy.Name = $"{stem} {n}";
        Bookmarks.Insert(at + 1, copy);
        return copy;
    }

    public bool SetNote(string id, string note)
    {
        if (Find(id) is not { } bookmark || bookmark.Note == note.Trim()) return false;
        bookmark.Note = note.Trim();
        return true;
    }

    /// <summary>Give bookmarks a colour ("#rrggbb"), or none (empty). Returns how many changed.</summary>
    public int SetColour(IEnumerable<string> ids, string colour)
    {
        int changed = 0;
        foreach (string id in ids)
        {
            if (Find(id) is not { } bookmark || bookmark.Colour == colour) continue;
            bookmark.Colour = colour;
            changed++;
        }
        return changed;
    }

    /// <summary>Give a bookmark a number key (1 to 9), or none (0). A key belongs to one bookmark: whichever had it loses it.</summary>
    public bool SetKey(string id, int key)
    {
        if (Find(id) is not { } bookmark || key < 0 || key > Keys || bookmark.Key == key) return false;
        if (key > 0)
            foreach (Bookmark other in Bookmarks.Where(b => b.Key == key)) other.Key = 0;
        bookmark.Key = key;
        return true;
    }

    /// <summary>Note that a bookmark was gone to just now.</summary>
    public bool Touch(string id)
    {
        if (Find(id) is not { } bookmark) return false;
        bookmark.Used = Now();
        return true;
    }

    /// <summary>Move a bookmark (or a folder) one place up or down among its neighbours: a bookmark within its folder, a folder among the folders.</summary>
    public bool Move(string id, bool up)
    {
        if (IsFolder(id))
        {
            int f = Folders.FindIndex(x => x.Id == id), g = f + (up ? -1 : 1);
            if (g < 0 || g >= Folders.Count) return false;
            (Folders[f], Folders[g]) = (Folders[g], Folders[f]);
            return true;
        }
        int at = Bookmarks.FindIndex(b => b.Id == id);
        if (at < 0) return false;
        string folder = Bookmarks[at].Folder;
        int to = at;
        do to += up ? -1 : 1;
        while (to >= 0 && to < Bookmarks.Count && Bookmarks[to].Folder != folder);
        if (to < 0 || to >= Bookmarks.Count) return false;
        (Bookmarks[at], Bookmarks[to]) = (Bookmarks[to], Bookmarks[at]);
        return true;
    }

    /// <summary>
    /// Put bookmarks into a folder (or into none, with an empty id), keeping
    /// their order among themselves. They go in front of the bookmark named
    /// by <paramref name="before"/>, or at the end when that is empty or is
    /// one of those being moved. Returns false if nothing was moved.
    /// </summary>
    public bool MoveTo(IEnumerable<string> ids, string folder, string before = "")
    {
        if (folder.Length > 0 && !IsFolder(folder)) return false;
        HashSet<string> wanted = new(ids);
        List<Bookmark> moving = Bookmarks.Where(b => wanted.Contains(b.Id)).ToList();
        if (moving.Count == 0) return false;
        string was = string.Join(",", Bookmarks.Select(b => b.Id + ":" + b.Folder));
        if (wanted.Contains(before)) before = "";
        Bookmarks.RemoveAll(b => wanted.Contains(b.Id));
        foreach (Bookmark bookmark in moving) bookmark.Folder = folder;
        int at = before.Length > 0 ? Bookmarks.FindIndex(b => b.Id == before) : -1;
        if (at < 0)
        {
            // The end of that folder: after the last bookmark already in it.
            at = Bookmarks.FindLastIndex(b => b.Folder == folder) + 1;
            if (at == 0) at = Bookmarks.Count;
        }
        Bookmarks.InsertRange(at, moving);
        return was != string.Join(",", Bookmarks.Select(b => b.Id + ":" + b.Folder));
    }

    /// <summary>
    /// Put the bookmarks of one folder (or those in no folder, with an
    /// empty id) into an order. Names and bones go A to Z; the newest and
    /// the most recently used come first. Returns false if they were
    /// already in that order.
    /// </summary>
    public bool Sort(string folder, BookmarkOrder order, Func<string, string?>? scanName = null)
    {
        List<int> places = Enumerable.Range(0, Bookmarks.Count).Where(i => Bookmarks[i].Folder == folder).ToList();
        List<Bookmark> group = places.Select(i => Bookmarks[i]).ToList();
        IComparer<string> text = NaturalOrder.Instance;
        IEnumerable<Bookmark> sorted = order switch
        {
            BookmarkOrder.Name => group.OrderBy(b => b.Name, text),
            BookmarkOrder.Bone => group.OrderBy(b => scanName?.Invoke(b.Scan) ?? "￿", text).ThenBy(b => b.Name, text),
            BookmarkOrder.NewestFirst => group.OrderByDescending(b => b.Created, StringComparer.Ordinal),
            _ => group.OrderByDescending(b => b.Used, StringComparer.Ordinal),
        };
        List<Bookmark> result = sorted.ToList();
        if (result.SequenceEqual(group)) return false;
        for (int i = 0; i < places.Count; i++) Bookmarks[places[i]] = result[i];
        return true;
    }

    /// <summary>Sort every folder and the bookmarks in no folder. With the name order, the folders themselves are put A to Z as well.</summary>
    public bool SortAll(BookmarkOrder order, Func<string, string?>? scanName = null)
    {
        bool changed = false;
        foreach (string folder in Folders.Select(f => f.Id).Append("").ToList()) changed |= Sort(folder, order, scanName);
        if (order == BookmarkOrder.Name)
        {
            IComparer<string> text = NaturalOrder.Instance;
            List<BookmarkFolder> sorted = Folders.OrderBy(f => f.Name, text).ToList();
            if (!sorted.SequenceEqual(Folders)) { Folders = sorted; changed = true; }
        }
        return changed;
    }

    // ---- Folders ------------------------------------------------------------------

    /// <summary>A name for a new folder that no other folder has.</summary>
    public string FolderNameFor(string wanted)
    {
        string stem = wanted.Trim().Length > 0 ? wanted.Trim() : "New folder";
        if (Folders.All(f => f.Name != stem)) return stem;
        for (int n = 2; ; n++)
            if (Folders.All(f => f.Name != $"{stem} {n}")) return $"{stem} {n}";
    }

    /// <summary>Add a folder at the end of the folders.</summary>
    public BookmarkFolder AddFolder(string name)
    {
        BookmarkFolder folder = new() { Id = NewId("f", Folders.Select(f => f.Id)), Name = FolderNameFor(name) };
        Folders.Add(folder);
        return folder;
    }

    /// <summary>Give a folder a new name. An empty name is not taken.</summary>
    public bool RenameFolder(string id, string name)
    {
        if (FindFolder(id) is not { } folder || name.Trim().Length == 0) return false;
        folder.Name = name.Trim();
        return true;
    }

    /// <summary>Take a folder away. Its bookmarks either go with it or are kept, in no folder.</summary>
    public bool RemoveFolder(string id, bool withBookmarks)
    {
        if (!IsFolder(id)) return false;
        if (withBookmarks) Bookmarks.RemoveAll(b => b.Folder == id);
        else
        {
            // Kept bookmarks join the end of those in no folder, in the order they had.
            List<Bookmark> kept = In(id).ToList();
            Bookmarks.RemoveAll(b => b.Folder == id);
            foreach (Bookmark bookmark in kept) bookmark.Folder = "";
            Bookmarks.AddRange(kept);
        }
        Folders.RemoveAll(f => f.Id == id);
        return true;
    }

    /// <summary>Put a folder in front of another, or at the end of the folders when <paramref name="before"/> is empty.</summary>
    public bool MoveFolder(string id, string before = "")
    {
        if (FindFolder(id) is not { } folder || before == id) return false;
        string was = string.Join(",", Folders.Select(f => f.Id));
        Folders.Remove(folder);
        int at = before.Length > 0 ? Folders.FindIndex(f => f.Id == before) : -1;
        Folders.Insert(at < 0 ? Folders.Count : at, folder);
        return was != string.Join(",", Folders.Select(f => f.Id));
    }

    // ---- Sharing ------------------------------------------------------------------

    /// <summary>A list holding copies of some of these bookmarks (all of them, when none are named) and the folders they are in: to save to a file for someone else, or as a spare.</summary>
    public BookmarkList Export(IEnumerable<string>? ids = null)
    {
        HashSet<string>? wanted = ids == null ? null : new HashSet<string>(ids);
        BookmarkList copy = new();
        foreach (Bookmark bookmark in Bookmarks.Where(b => wanted == null || wanted.Contains(b.Id)))
        {
            Bookmark one = bookmark.Copy();
            one.Used = "";
            copy.Bookmarks.Add(one);
        }
        foreach (BookmarkFolder folder in Folders.Where(f => wanted == null || copy.Bookmarks.Any(b => b.Folder == f.Id)))
            copy.Folders.Add(new BookmarkFolder { Id = folder.Id, Name = folder.Name });
        return copy;
    }

    /// <summary>
    /// Bring in the bookmarks of another list, adding to this one. A folder
    /// joins the folder of the same name here, if there is one. A bookmark
    /// that is already here (same scan, name, view and view panels) is not
    /// added twice. Number keys already in use here are kept by their owners.
    /// </summary>
    public BookmarkImport Import(BookmarkList other)
    {
        Dictionary<string, string> folderHere = new();
        int folders = 0;
        foreach (BookmarkFolder folder in other.Folders)
        {
            if (Folders.FirstOrDefault(f => string.Equals(f.Name, folder.Name, StringComparison.OrdinalIgnoreCase)) is { } same) folderHere[folder.Id] = same.Id;
            else if (other.Bookmarks.Any(b => b.Folder == folder.Id))
            {
                folderHere[folder.Id] = AddFolder(folder.Name).Id;
                folders++;
            }
        }
        int added = 0, here = 0;
        foreach (Bookmark bookmark in other.Bookmarks)
        {
            if (Bookmarks.Any(b => SameView(b, bookmark) && b.Name == bookmark.Name && KeptPanels.Same(b.Panels, bookmark.Panels))) { here++; continue; }
            Bookmark one = bookmark.Copy();
            one.Id = NewBookmarkId();
            one.Folder = folderHere.TryGetValue(bookmark.Folder, out string? folder) ? folder : "";
            if (one.Key != 0 && ByKey(one.Key) != null) one.Key = 0;
            one.Used = "";
            if (one.Created.Length == 0) one.Created = Now();
            Bookmarks.Add(one);
            added++;
        }
        return new BookmarkImport(added, here, folders, "");
    }

    /// <summary>Bring in the bookmarks kept in a file made by "Export".</summary>
    public BookmarkImport ImportFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return new BookmarkImport(0, 0, 0, "There is no such file.");
            return Import(FromText(File.ReadAllText(path)));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new BookmarkImport(0, 0, 0, "That file could not be read as bookmarks: " + e.Message);
        }
    }

    /// <summary>The same scan seen the same way and drawn the same way, to within what the eye could tell.</summary>
    public static bool SameView(Bookmark a, Bookmark b)
    {
        if (a.Scan != b.Scan || (a.Surface ?? "") != (b.Surface ?? "") || (a.Section ?? "") != (b.Section ?? "")) return false;
        if (Math.Abs(a.Distance - b.Distance) > Math.Max(Math.Abs(a.Distance), 1e-9) * 1e-4) return false;
        double scale = Math.Max(Math.Abs(a.Distance), 1e-9) * 1e-4;
        for (int i = 0; i < 3; i++)
            if (Math.Abs(a.Centre[i] - b.Centre[i]) > scale) return false;
        // A turn and its negative are the same turn.
        double dot = 0;
        for (int i = 0; i < 4; i++) dot += a.Orientation[i] * b.Orientation[i];
        return Math.Abs(Math.Abs(dot) - 1.0) < 1e-6;
    }
}

/// <summary>A to Z without regard to capitals, with numbers in their counting order: "Rib 2" before "Rib 10".</summary>
public sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new();

    public int Compare(string? a, string? b)
    {
        a ??= "";
        b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                string x = a[si..i].TrimStart('0'), y = b[sj..j].TrimStart('0');
                if (x.Length != y.Length) return x.Length.CompareTo(y.Length);
                int digits = string.CompareOrdinal(x, y);
                if (digits != 0) return digits;
                continue;
            }
            int letters = string.Compare(a, i, b, j, 1, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase);
            if (letters != 0) return letters;
            i++;
            j++;
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }
}

/// <summary>The small pictures kept with bookmarks: one file for each, named by the bookmark's id, in a folder beside the list.</summary>
public static class BookmarkPictures
{
    /// <summary>The folder for the pictures that go with a bookmarks file; empty when there is no file.</summary>
    public static string FolderFor(string bookmarksFile) =>
        bookmarksFile.Length == 0 ? "" : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(bookmarksFile))!, Path.GetFileNameWithoutExtension(bookmarksFile) + "-pictures");

    public static string FileFor(string bookmarksFile, string id) =>
        bookmarksFile.Length == 0 || id.Length == 0 ? "" : Path.Combine(FolderFor(bookmarksFile), id + ".png");

    /// <summary>Delete the pictures of bookmarks that are no longer in the list. Done when the app starts, so that taking a deletion back still finds its picture.</summary>
    public static int Prune(string bookmarksFile, BookmarkList list)
    {
        string folder = FolderFor(bookmarksFile);
        if (folder.Length == 0 || !Directory.Exists(folder)) return 0;
        HashSet<string> kept = new(list.Bookmarks.Select(b => b.Id), StringComparer.OrdinalIgnoreCase);
        int gone = 0;
        try
        {
            foreach (string file in Directory.GetFiles(folder, "*.png"))
            {
                if (kept.Contains(Path.GetFileNameWithoutExtension(file))) continue;
                File.Delete(file);
                gone++;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return gone;
    }
}
