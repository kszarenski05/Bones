// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core;

/// <summary>
/// The help's table of contents (page M11), and the tutorial's: a plain
/// text file that gives the groups in order, each on a line of its own,
/// and under it what the group holds, in order, a line "- id" each. A line
/// beginning "#" is a note for whoever writes it. "contents.txt" in the
/// help folder lists the topics; "contents.txt" in its lessons folder lists
/// the tutorial's lessons.
/// </summary>
public static class HelpContents
{
    /// <summary>The file's name, in the help folder and in its lessons folder.</summary>
    public const string FileName = "contents.txt";

    /// <summary>One group of the contents: its title, and the ids of what it holds.</summary>
    public sealed class Group
    {
        public string Title = "";
        public List<string> Ids = new();
    }

    private static readonly Regex Entry = new(@"^- (?<id>[a-z0-9-]+)$");

    /// <summary>Read a table of contents. What cannot be read is said in <paramref name="problems"/>.</summary>
    public static List<Group> Read(string text, out List<string> problems)
    {
        problems = new List<string>();
        List<Group> groups = new();
        int lineNumber = 0;
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith('-'))
            {
                Match entry = Entry.Match(line);
                if (!entry.Success) problems.Add($"line {lineNumber}: \"{line}\" is not \"- \" and an id in lower-case letters, digits and -");
                else if (groups.Count == 0) problems.Add($"line {lineNumber}: \"{line}\" comes before any group");
                else groups[^1].Ids.Add(entry.Groups["id"].Value);
                continue;
            }
            groups.Add(new Group { Title = line });
        }
        foreach (Group empty in groups.Where(g => g.Ids.Count == 0)) problems.Add($"the group \"{empty.Title}\" holds nothing");
        foreach (IGrouping<string, string> twice in groups.SelectMany(g => g.Ids).GroupBy(i => i).Where(g => g.Count() > 1))
            problems.Add($"\"{twice.Key}\" is listed more than once");
        foreach (IGrouping<string, Group> twice in groups.GroupBy(g => g.Title).Where(g => g.Count() > 1))
            problems.Add($"the group \"{twice.Key}\" is there more than once");
        return problems.Count == 0 || groups.Count > 0 ? groups : new List<Group>();
    }

    /// <summary>What does not agree between a table of contents and what there is: an id listed that does not exist, one that exists and is not listed.</summary>
    public static List<string> ProblemsWith(IReadOnlyList<Group> groups, IEnumerable<string> existing)
    {
        HashSet<string> there = existing.ToHashSet(), listed = groups.SelectMany(g => g.Ids).ToHashSet();
        List<string> problems = listed.Where(id => !there.Contains(id)).Select(id => $"\"{id}\" is in the contents and does not exist").ToList();
        problems.AddRange(there.Where(id => !listed.Contains(id)).OrderBy(id => id, System.StringComparer.Ordinal).Select(id => $"\"{id}\" is not in the contents"));
        return problems;
    }
}
