// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Say the name (L-71; page S4's board S4-sound, D-255): a speaker button
/// beside a name, pressed to hear it; with "By themselves too", a name is
/// also said without a press (the right answer once a question is
/// answered, each step of Learn this bone and of a tour). The voices are
/// the computer's own: nothing is recorded and nothing leaves it. Never
/// beside a name a question hides.
/// </summary>
public partial class Main
{
    /// <summary>For tests: what would have been said is kept here and nothing is spoken.</summary>
    private List<string>? _saidOverride;
    /// <summary>For tests: the computer's voices as (id, name, language).</summary>
    private List<(string Id, string Name, string Language)>? _voicesOverride;
    private List<(string Id, string Name, string Language)>? _voices;
    private string _lastSaid = "";

    /// <summary>Speaker buttons stand beside names: Say the names is not Off.</summary>
    private bool SpeakersShown => _studyFile.Settings.SayNames != SayNames.Off;
    /// <summary>Names are also said without a press.</summary>
    private bool SaidByThemselves => _studyFile.Settings.SayNames == SayNames.Themselves;

    /// <summary>The computer's voices, English ones first; none where it has no voice (or no window, as in a test run).</summary>
    private List<(string Id, string Name, string Language)> Voices()
    {
        if (_voicesOverride != null) return _voicesOverride;
        if (_voices != null) return _voices;
        List<(string Id, string Name, string Language)> found = new();
        if (DisplayServer.GetName() != "headless" && DisplayServer.HasFeature(DisplayServer.Feature.TextToSpeech))
        {
            foreach (Godot.Collections.Dictionary voice in DisplayServer.TtsGetVoices())
            {
                string id = voice.TryGetValue("id", out Variant i) ? i.AsString() : "";
                if (id.Length == 0) continue;
                found.Add((id, voice.TryGetValue("name", out Variant n) ? n.AsString() : id, voice.TryGetValue("language", out Variant l) ? l.AsString() : ""));
            }
        }
        _voices = found.OrderBy(v => v.Language.StartsWith("en", System.StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(v => v.Name, System.StringComparer.OrdinalIgnoreCase).ToList();
        return _voices;
    }

    /// <summary>A voice as the settings list it: its name, and its language where the name does not say it ("Hazel · English (United Kingdom)").</summary>
    private static string VoiceWords((string Id, string Name, string Language) voice)
    {
        string name = voice.Name.Trim().Length > 0 ? voice.Name.Trim() : voice.Id;
        if (voice.Language.Length == 0 || name.Contains('(')) return name;
        try
        {
            return $"{name} · {CultureInfo.GetCultureInfo(voice.Language.Replace('_', '-')).EnglishName}";
        }
        catch (CultureNotFoundException)
        {
            return $"{name} · {voice.Language}";
        }
    }

    /// <summary>Say words now with the chosen voice at the chosen pace, in place of whatever was being said.</summary>
    private void SayNow(string words)
    {
        words = SpokenVoice.Plain(words);
        if (words.Length == 0) return;
        _lastSaid = words;
        if (_saidOverride != null)
        {
            _saidOverride.Add(words);
            return;
        }
        string voice = SpokenVoice.VoiceFor(_studyFile.Settings.Voice, Voices().Select(v => (v.Id, v.Language)).ToList());
        if (voice.Length == 0) return;
        DisplayServer.TtsStop();
        DisplayServer.TtsSpeak(words, voice, 60, 1f, SpokenVoice.Rate(_studyFile.Settings.VoicePace));
    }

    /// <summary>Say a name without a press, where "By themselves too" is chosen.</summary>
    private void SayByItself(string words)
    {
        if (SaidByThemselves) SayNow(words);
    }

    /// <summary>A speaker button for a name: pressed, the name is said. <paramref name="words"/> gives the name of the moment.</summary>
    private SpeakerButton NewSpeaker(string name, System.Func<string> words)
    {
        SpeakerButton speaker = new() { Name = name };
        speaker.TooltipText = Bones.Ui.Tips.Text("Say this name aloud, in the computer's own voice. The voice and its pace, and saying names without a press, are in Study settings");
        speaker.Pressed += () => SayNow(words());
        return speaker;
    }
}
