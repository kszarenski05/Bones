// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core;

/// <summary>
/// The advanced help's topics (R-61): one plain text file for each thing
/// that can act on the model or on how it is seen, written for students,
/// shipped with the app in its "help" folder. Every topic has the same
/// seven parts, in order, each under its own heading:
///   # The topic's title
///   Found in: where it is reached (menu, right-click, key)
///   ## What it is
///   ## What it can show you
///   ## When to use it, and why
///   ## How to use it
///   ## Reading the result
///   ## Limits and cautions
///   ## Related topics
/// Steps are lines beginning "1. ", "2. "…; related topics are lines
/// "- [Title](topic-id)". A picture is a line
///   ![What it shows](picture: name | scan id | display words | view way | subject what | open what)
/// whose recipe the app's help-picture mode follows to make the picture,
/// with everything but its subject hidden. The words: scan a scan's id, or
/// "skeleton" for the whole skeleton; display as for "--display="
/// (curvature, thickness, plain, …; "none" for nothing);
/// view front (as the scan opens), turned (a drag across and a little
/// down), close (turned, and nearer; closer is nearer still), or a quarter turn as the turn buttons
/// give it: left, right, up, down, or back (half a turn); subject "bone"
/// (the scan alone, framed on it), "bone with X, Y" (the scan with what is
/// drawn over it for the feature explained: "marks" for its marks and their
/// names, or a control on the view by its name), "control Name" (one
/// control of the window alone, cropped to it), "controls X, Y" (several
/// that belong together) or "window Name" (one of the app's own windows).
/// A recipe may also name what is opened or made for it, once the scan is
/// shown: "open facts" (the Facts part of the right edge), "open distance"
/// (a distance placed on the bone), "open study" (the Study panel): one of
/// <see cref="Opens"/>. It is closed, and what was made taken away, after
/// the picture.
/// </summary>
public static class HelpTopics
{
    /// <summary>The seven parts of every topic, in order.</summary>
    public static readonly string[] Parts =
    {
        "What it is", "What it can show you", "When to use it, and why", "How to use it",
        "Reading the result", "Limits and cautions", "Related topics",
    };

    /// <summary>Where a topic says it is found.</summary>
    public const string FoundIn = "Found in:";

    /// <summary>The views a picture can be taken from.</summary>
    public static readonly string[] Views = { "front", "turned", "close", "closer", "left", "right", "back", "up", "down" };

    /// <summary>What a picture may have opened or made for it, once its scan is shown (nothing, for many).</summary>
    public static readonly string[] Opens =
    {
        // Facts, attachments, and the questions beyond names (Stage 10).
        "facts", "attachments", "beyond-names",
        // The window and finding a bone.
        "skeleton-panel", "bookmarks-panel", "study-panel", "find", "map-card", "turning-part", "on-now", "display-part",
        // Marks and measurements, placed on the bone for the picture and taken away after it.
        "point", "line", "area", "paint", "marks", "distance", "polygon", "angle", "board", "sphere", "circle", "plane", "cylinder", "height",
        "covered", "checklist", "marking", "table", "magnifier",
        // Slices.
        "slice", "slice-face", "slice-facing", "two-ends", "slice-outside", "slice-box", "kept-slice",
        // Comparing.
        "view-panels", "side-by-side",
        // Studying.
        "plan", "question", "answered", "find-it", "mystery", "learn", "results", "study-settings",
        "paper-first", "paper-station", "paper-sheet", "make-paper",
        // Windows of the app's own, and strips over the view.
        "tour", "pictures", "sheet", "about", "model-folders", "sources", "scale", "rulers", "preferences", "keys", "colour-codes", "set-up", "help", "tutorial", "this-scan",
    };

    /// <summary>The words a picture's display may use (as "--display=" takes them).</summary>
    public static readonly string[] DisplayWords =
    {
        "none", "curvature", "thickness", "finedetail", "broaddetail", "plain", "parallel", "seethrough", "triangles",
        "inside", "flat", "strong", "edges", "scalebar", "directions", "white", "grey", "black", "section", "magnifier", "raking", "headlight", "rulers", "grid",
    };

    /// <summary>The word a picture's scan is given by when it is of the whole skeleton.</summary>
    public const string WholeSkeleton = "skeleton";

    private static readonly Regex PictureLine = new(@"^!\[(?<caption>[^\]]*)\]\(picture:(?<recipe>[^)]*)\)\s*$");
    private static readonly Regex RelatedLine = new(@"^- \[(?<title>[^\]]+)\]\((?<id>[a-z0-9-]+)\)\s*$");
    private static readonly Regex PictureName = new(@"^[a-z0-9-]+$");

    /// <summary>One picture of a topic, and how it is made.</summary>
    public sealed class Picture
    {
        public string Name = "";
        public string Caption = "";
        public string Scan = "";
        public List<string> Display = new();
        public string View = "front";
        /// <summary>"bone", "control" (its name in Control; the others that belong with it in With), or "window" (its name in Control).</summary>
        public string Subject = "bone";
        public string Control = "";
        /// <summary>What stays with the subject: over a bone, "marks" or the names of controls on the view; beside a control, the others of its group.</summary>
        public List<string> With = new();
        /// <summary>One of <see cref="Opens"/>, or "" when nothing is opened for it.</summary>
        public string Open = "";
        /// <summary>The picture's file, in the help's pictures folder.</summary>
        public string FileName => Name + ".png";
    }

    /// <summary>One topic, as read from its file.</summary>
    public sealed class Topic
    {
        public string Id = "";
        public string Title = "";
        public string FoundIn = "";
        /// <summary>Each part's text (lines), by part name, in order.</summary>
        public List<(string Part, List<string> Lines)> Sections = new();
        public List<Picture> Pictures = new();
        public List<(string Title, string Id)> Related = new();
        /// <summary>What is wrong with the file, if anything.</summary>
        public List<string> Problems = new();

        public List<string> LinesOf(string part) => Sections.FirstOrDefault(s => s.Part == part).Lines ?? new List<string>();

        /// <summary>The numbered steps of "How to use it".</summary>
        public List<string> Steps => LinesOf("How to use it").Where(l => Regex.IsMatch(l, @"^\d+\. ")).ToList();

        /// <summary>All the topic's words, for searching.</summary>
        public string Text => string.Join("\n", new[] { Title, FoundIn }.Concat(Sections.SelectMany(s => s.Lines.Prepend(s.Part))));
    }

    /// <summary>Read every topic in a folder ("*.md", the file's name without ".md" is the topic's id), in order of id.</summary>
    public static List<Topic> ReadFolder(string folder)
    {
        if (!Directory.Exists(folder)) return new List<Topic>();
        return Directory.GetFiles(folder, "*.md").OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => Read(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))).ToList();
    }

    /// <summary>Read one topic from its text.</summary>
    public static Topic Read(string id, string text)
    {
        Topic topic = new() { Id = id };
        if (!PictureName.IsMatch(id)) topic.Problems.Add($"the file's name \"{id}\" is not lower-case letters, digits and -");
        List<string>? current = null;
        int lineNumber = 0;
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            lineNumber++;
            string line = raw.TrimEnd();
            if (line.StartsWith("# "))
            {
                if (topic.Title.Length > 0) topic.Problems.Add($"line {lineNumber}: a second title");
                topic.Title = line[2..].Trim();
                continue;
            }
            if (line.StartsWith("## "))
            {
                string part = line[3..].Trim();
                if (!Parts.Contains(part)) topic.Problems.Add($"line {lineNumber}: \"{part}\" is not one of the seven parts");
                current = new List<string>();
                topic.Sections.Add((part, current));
                continue;
            }
            if (current == null)
            {
                if (line.StartsWith(FoundIn)) topic.FoundIn = line[FoundIn.Length..].Trim();
                else if (line.Length > 0 && topic.Title.Length > 0) topic.Problems.Add($"line {lineNumber}: text before the first part");
                continue;
            }
            current.Add(line);
            if (line.StartsWith("!["))
            {
                Match picture = PictureLine.Match(line);
                if (!picture.Success) topic.Problems.Add($"line {lineNumber}: a picture line that cannot be read");
                else if (ReadRecipe(picture.Groups["recipe"].Value, picture.Groups["caption"].Value, out Picture? made, out string problem)) topic.Pictures.Add(made!);
                else topic.Problems.Add($"line {lineNumber}: {problem}");
            }
            if (topic.Sections[^1].Part == "Related topics" && line.StartsWith("- "))
            {
                Match related = RelatedLine.Match(line);
                if (related.Success) topic.Related.Add((related.Groups["title"].Value, related.Groups["id"].Value));
                else topic.Problems.Add($"line {lineNumber}: a related topic that cannot be read");
            }
        }
        if (topic.Title.Length == 0) topic.Problems.Add("no title");
        if (topic.FoundIn.Length == 0) topic.Problems.Add("no \"Found in:\" line");
        string[] partsFound = topic.Sections.Select(s => s.Part).ToArray();
        if (!partsFound.SequenceEqual(Parts)) topic.Problems.Add("its parts are not the seven, in order: " + string.Join(", ", partsFound));
        foreach ((string part, List<string> lines) in topic.Sections)
            if (lines.All(l => l.Trim().Length == 0)) topic.Problems.Add($"\"{part}\" is empty");
        if (topic.Steps.Count == 0) topic.Problems.Add("\"How to use it\" has no numbered steps");
        if (topic.Pictures.Count == 0) topic.Problems.Add("no pictures");
        return topic;
    }

    /// <summary>Read a picture's recipe: "name | scan id | display words | view way | subject what" (and "| open what", where something is opened for it).</summary>
    public static bool ReadRecipe(string recipe, string caption, out Picture? picture, out string problem)
    {
        picture = null;
        problem = "";
        string[] fields = recipe.Split('|').Select(f => f.Trim()).ToArray();
        if (fields.Length == 0 || !PictureName.IsMatch(fields[0]))
        {
            problem = "a picture's name must come first, in lower-case letters, digits and -";
            return false;
        }
        Picture made = new() { Name = fields[0], Caption = caption.Trim() };
        foreach (string field in fields.Skip(1))
        {
            int space = field.IndexOf(' ');
            string word = space < 0 ? field : field[..space], value = space < 0 ? "" : field[(space + 1)..].Trim();
            switch (word)
            {
                case "scan":
                    made.Scan = value;
                    break;
                case "display":
                    made.Display = value.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0).ToList();
                    if (made.Display.FirstOrDefault(w => !DisplayWords.Contains(w)) is { } unknown)
                    {
                        problem = $"picture {made.Name}: \"{unknown}\" is not a display word";
                        return false;
                    }
                    break;
                case "view":
                    if (!Views.Contains(value))
                    {
                        problem = $"picture {made.Name}: the view must be {string.Join(", ", Views)}";
                        return false;
                    }
                    made.View = value;
                    break;
                case "subject":
                    List<string> Names(string list) => list.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                    if (value == "bone") made.Subject = "bone";
                    else if (value.StartsWith("bone with ") && Names(value[10..]) is { Count: > 0 } over)
                    {
                        made.Subject = "bone";
                        made.With = over;
                    }
                    else if (value.StartsWith("controls ") && Names(value[9..]) is { Count: > 1 } group)
                    {
                        made.Subject = "control";
                        made.Control = group[0];
                        made.With = group.Skip(1).ToList();
                    }
                    else if (value.StartsWith("control ") && value.Length > 8)
                    {
                        made.Subject = "control";
                        made.Control = value[8..].Trim();
                    }
                    else if (value.StartsWith("window ") && value.Length > 7)
                    {
                        made.Subject = "window";
                        made.Control = value[7..].Trim();
                    }
                    else
                    {
                        problem = $"picture {made.Name}: the subject must be \"bone\", \"bone with\" what is drawn over it, \"control\" and a control's name, \"controls\" and several, or \"window\" and a window's name";
                        return false;
                    }
                    break;
                case "open":
                    if (!Opens.Contains(value))
                    {
                        problem = $"picture {made.Name}: what is opened must be {string.Join(", ", Opens)}";
                        return false;
                    }
                    made.Open = value;
                    break;
                default:
                    problem = $"picture {made.Name}: \"{word}\" is not a part of a recipe (scan, display, view, subject, open)";
                    return false;
            }
        }
        if (made.Scan.Length == 0)
        {
            problem = $"picture {made.Name}: no scan named";
            return false;
        }
        if (made.Caption.Length == 0)
        {
            problem = $"picture {made.Name}: no words saying what it shows";
            return false;
        }
        picture = made;
        return true;
    }

    /// <summary>What is wrong across all the topics: problems in each, related topics that do not exist, picture names used twice.</summary>
    public static List<string> ProblemsAcross(IReadOnlyList<Topic> topics)
    {
        List<string> problems = new();
        Dictionary<string, string> titles = topics.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First().Title);
        foreach (Topic topic in topics)
        {
            problems.AddRange(topic.Problems.Select(p => $"{topic.Id}: {p}"));
            foreach ((string title, string id) in topic.Related)
            {
                if (!titles.TryGetValue(id, out string? named)) problems.Add($"{topic.Id}: the related topic \"{id}\" does not exist");
                else if (named != title) problems.Add($"{topic.Id}: the related topic \"{id}\" is called \"{named}\", not \"{title}\"");
                if (id == topic.Id) problems.Add($"{topic.Id}: it names itself as a related topic");
            }
        }
        foreach (IGrouping<string, string> twice in topics.SelectMany(t => t.Pictures.Select(p => p.Name)).GroupBy(n => n).Where(g => g.Count() > 1))
            problems.Add($"the picture name \"{twice.Key}\" is used more than once");
        return problems;
    }

    /// <summary>The topics whose title or words hold every word searched for (case ignored), those with them in the title first.</summary>
    public static List<Topic> Search(IReadOnlyList<Topic> topics, string words)
    {
        string[] wanted = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (wanted.Length == 0) return new List<Topic>();
        bool Has(string text) => wanted.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        return topics.Where(t => Has(t.Text)).OrderByDescending(t => Has(t.Title)).ThenBy(t => t.Title, StringComparer.Ordinal).ToList();
    }
}
