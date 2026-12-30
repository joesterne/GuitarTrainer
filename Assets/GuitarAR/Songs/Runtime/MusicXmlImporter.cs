using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace GuitarAR.Songs
{
    /// <summary>MusicXML, as exported by MuseScore, Sibelius, Finale, Dorico and most others.</summary>
    sealed class MusicXmlImporter
    {
        readonly XElement _root;
        readonly Song _song = new Song { Format = SongFormat.MusicXml };

        public MusicXmlImporter(XElement root) => _root = root.Name.LocalName == "score-timewise" ? ToPartwise(root) : root;

        /// <summary>The rarer layout has the parts inside the measures. Turn it inside out.</summary>
        static XElement ToPartwise(XElement timewise)
        {
            var result = new XElement("score-partwise", timewise.Elements().Where(e => e.Name.LocalName != "measure"));
            var parts = new Dictionary<string, XElement>();
            foreach (XElement measure in timewise.Elements("measure"))
            {
                foreach (XElement part in measure.Elements("part"))
                {
                    string id = (string)part.Attribute("id") ?? "";
                    if (!parts.TryGetValue(id, out XElement target))
                    {
                        parts[id] = target = new XElement("part", new XAttribute("id", id));
                        result.Add(target);
                    }
                    target.Add(new XElement("measure", measure.Attributes(), part.Elements()));
                }
            }
            return result;
        }

        public Song Read()
        {
            ReadCredits();
            List<XElement> parts = _root.Elements("part").ToList();
            BuildMeasures(parts);
            Dictionary<string, XElement> list = _root.Element("part-list")?.Elements("score-part")
                .GroupBy(p => (string)p.Attribute("id") ?? "").ToDictionary(g => g.Key, g => g.First()) ?? new Dictionary<string, XElement>();
            for (int i = 0; i < parts.Count; i++)
            {
                list.TryGetValue((string)parts[i].Attribute("id") ?? "", out XElement description);
                new PartReader(_song, description, i == 0).Read(parts[i]);
            }
            return _song;
        }

        void ReadCredits()
        {
            string workTitle = Text(_root.Element("work"), "work-title"), movement = Text(_root, "movement-title");
            _song.Title = workTitle.Length > 0 ? workTitle : movement;
            if (movement != _song.Title) _song.Subtitle = movement;
            XElement identification = _root.Element("identification");
            if (identification == null) return;
            foreach (XElement creator in identification.Elements("creator"))
            {
                switch ((string)creator.Attribute("type"))
                {
                    case "composer": _song.Composer = creator.Value.Trim(); break;
                    case "lyricist":
                    case "poet": _song.Lyricist = creator.Value.Trim(); break;
                    case "artist": _song.Artist = creator.Value.Trim(); break;
                }
            }
            _song.Copyright = string.Join("\n", identification.Elements("rights").Select(r => r.Value.Trim()));
        }

        /// <summary>Every part shares one set of measures, so their lengths come from all parts together.</summary>
        void BuildMeasures(List<XElement> parts)
        {
            var filled = new List<double>();
            foreach (XElement part in parts)
            {
                double divisions = 1;
                int index = 0;
                foreach (XElement xml in part.Elements("measure"))
                {
                    double longest = 0, position = 0;
                    foreach (XElement e in xml.Elements())
                    {
                        if (e.Name.LocalName == "attributes") divisions = Math.Max(1e-6, Number(e, "divisions", divisions));
                        position += Advance(e, divisions);
                        longest = Math.Max(longest, position);
                    }
                    if (index == filled.Count) filled.Add(0);
                    filled[index] = Math.Max(filled[index], longest);
                    index++;
                }
            }

            int start = 0;
            var current = new Measure();
            XElement first = parts.FirstOrDefault();
            List<XElement> measures = first?.Elements("measure").ToList() ?? new List<XElement>();
            int openEnding = 0;
            for (int i = 0; i < filled.Count; i++)
            {
                XElement xml = i < measures.Count ? measures[i] : null;
                var m = new Measure { Start = start, Beats = current.Beats, BeatUnit = current.BeatUnit, Fifths = current.Fifths, IsMinor = current.IsMinor };
                if (xml != null) ReadSignatures(xml, m);
                int nominal = (int)Math.Round(Song.TicksPerQuarter * 4.0 / m.BeatUnit * m.Beats);
                int actual = (int)Math.Round(filled[i]);
                // Measures can be short on purpose: pickups, and bars split by a repeat sign.
                bool split = (string)xml?.Attribute("implicit") == "yes" || i == 0;
                m.Length = actual == 0 || (actual < nominal && !split) ? nominal : actual;
                m.IsPickup = i == 0 && m.Length < nominal;
                if (xml != null) ReadBarlines(xml, m, ref openEnding);
                _song.Measures.Add(m);
                current = m;
                start = checked(start + m.Length);
            }

            // Marks may be written in any part.
            foreach (XElement part in parts)
            {
                int index = 0;
                foreach (XElement xml in part.Elements("measure"))
                {
                    if (index >= _song.Measures.Count) break;
                    ReadMarks(xml, _song.Measures[index++]);
                }
            }
        }

        static void ReadSignatures(XElement xml, Measure m)
        {
            foreach (XElement attributes in xml.Elements("attributes"))
            {
                XElement time = attributes.Element("time"), key = attributes.Element("key");
                if (time?.Element("beats") != null)
                {
                    // Compound signatures are written like "3+2".
                    int beats = time.Element("beats").Value.Split('+').Sum(b => int.TryParse(b.Trim(), out int n) ? n : 0);
                    int unit = (int)Number(time, "beat-type", 4);
                    if (beats > 0 && unit > 0)
                    {
                        m.Beats = beats;
                        m.BeatUnit = unit;
                    }
                }
                if (key?.Element("fifths") != null)
                {
                    m.Fifths = (int)Number(key, "fifths", 0);
                    m.IsMinor = Text(key, "mode") == "minor";
                }
            }
        }

        static void ReadBarlines(XElement xml, Measure m, ref int openEnding)
        {
            bool closes = false;
            foreach (XElement barline in xml.Elements("barline"))
            {
                XElement ending = barline.Element("ending"), repeat = barline.Element("repeat");
                if (ending != null)
                {
                    if ((string)ending.Attribute("type") == "start")
                    {
                        openEnding = 0;
                        foreach (string number in ((string)ending.Attribute("number") ?? "").Split(',', ' '))
                            if (int.TryParse(number, out int n) && n > 0 && n <= 30) openEnding |= 1 << (n - 1);
                    }
                    else closes = true;
                }
                if (repeat == null) continue;
                if ((string)repeat.Attribute("direction") == "forward") m.RepeatStart = true;
                else m.RepeatPlays = int.TryParse((string)repeat.Attribute("times"), out int times) && times > 1 ? times : 2;
            }
            m.Endings = openEnding;
            if (closes) openEnding = 0;
        }

        static void ReadMarks(XElement xml, Measure m)
        {
            foreach (XElement direction in xml.Elements("direction"))
            {
                foreach (XElement type in direction.Elements("direction-type"))
                {
                    if (type.Element("segno") != null) m.Marks |= MeasureMarks.Segno;
                    XElement rehearsal = type.Element("rehearsal");
                    if (rehearsal != null && rehearsal.Value.Trim().Length > 0) m.Section ??= rehearsal.Value.Trim();
                }
            }
            // "sound" is what the music does. The words and signs beside it are only its appearance.
            foreach (XElement sound in xml.Elements("sound").Concat(xml.Elements("direction").Elements("sound")))
            {
                if (sound.Attribute("segno") != null) m.Marks |= MeasureMarks.Segno;
                if (sound.Attribute("coda") != null) m.Marks |= MeasureMarks.Coda;
                if (sound.Attribute("tocoda") != null) m.Marks |= MeasureMarks.ToCoda;
                if (sound.Attribute("fine") != null) m.Marks |= MeasureMarks.Fine;
                if ((string)sound.Attribute("dacapo") == "yes") m.Jump = Jump.DaCapo;
                if (sound.Attribute("dalsegno") != null) m.Jump = Jump.DalSegno;
            }
        }

        /// <summary>How far an element moves the position in the measure, in ticks.</summary>
        static double Advance(XElement e, double divisions)
        {
            double ticks = Number(e, "duration", 0) * Song.TicksPerQuarter / divisions;
            switch (e.Name.LocalName)
            {
                case "note": return e.Element("chord") != null || e.Element("grace") != null ? 0 : ticks;
                case "forward": return ticks;
                case "backup": return -ticks;
                default: return 0;
            }
        }

        static string Text(XElement parent, string name) => parent?.Element(name)?.Value.Trim() ?? "";

        static double Number(XElement parent, string name, double fallback) => Parse(parent?.Element(name)?.Value, fallback);

        static double Parse(string text, double fallback) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;

        sealed class PartReader
        {
            readonly Song _song;
            readonly Part _part = new Part();
            readonly bool _isFirst;
            /// <summary>Drum sounds are named instruments. This gives each its General MIDI drum.</summary>
            readonly Dictionary<string, int> _drums = new Dictionary<string, int>();
            readonly SortedDictionary<int, int> _tuning = new SortedDictionary<int, int>();
            double _divisions = 1, _position;
            int _measureStart, _transpose, _velocity = 80, _chordStart;

            public PartReader(Song song, XElement description, bool isFirst)
            {
                _song = song;
                _isFirst = isFirst;
                song.Parts.Add(_part);
                if (description == null) return;
                _part.Name = Text(description, "part-name");
                bool first = true;
                foreach (XElement midi in description.Elements("midi-instrument"))
                {
                    if (Number(midi, "midi-channel", 1) == 10) _part.IsPercussion = true;
                    int drum = (int)Number(midi, "midi-unpitched", 0) - 1;
                    if (drum >= 0) _drums[(string)midi.Attribute("id") ?? ""] = drum;
                    if (!first) continue;
                    first = false;
                    _part.Program = (int)Number(midi, "midi-program", 1) - 1;
                    _part.Volume = Math.Max(0f, Math.Min(1f, (float)Number(midi, "volume", 80) / 100f));
                    _part.Pan = Math.Max(-1f, Math.Min(1f, (float)Number(midi, "pan", 0) / 90f));
                }
            }

            public void Read(XElement xml)
            {
                int index = 0;
                foreach (XElement measure in xml.Elements("measure"))
                {
                    _measureStart = _song.Measures[index++].Start;
                    _position = 0;
                    foreach (XElement e in measure.Elements())
                    {
                        switch (e.Name.LocalName)
                        {
                            case "attributes": ReadAttributes(e); break;
                            case "note": ReadNote(e); break;
                            case "harmony": ReadHarmony(e); break;
                            case "direction": ReadDirection(e); break;
                            case "sound": ReadSound(e, Now); break;
                        }
                        _position = Math.Max(0, _position + Advance(e, _divisions));
                    }
                }
                // MusicXML numbers staff lines from the bottom, so the last is the thinnest string.
                _part.Tuning.AddRange(_tuning.Values.Reverse());
            }

            int Now => _measureStart + (int)Math.Round(_position);

            void ReadAttributes(XElement e)
            {
                _divisions = Math.Max(1e-6, Number(e, "divisions", _divisions));
                _part.Staves = Math.Max(_part.Staves, (int)Number(e, "staves", 1));
                foreach (XElement clef in e.Elements("clef"))
                {
                    string sign = Text(clef, "sign");
                    if (sign == "percussion") sign = "P";
                    if (sign.Length != 1 || "GFCP".IndexOf(sign[0]) < 0) continue; // TAB isn't a clef for notes.
                    _part.Clefs.Add(new ClefChange
                    {
                        Tick = Now,
                        Staff = int.TryParse((string)clef.Attribute("number"), out int staff) ? staff : 1,
                        Sign = sign[0],
                        Line = (int)Number(clef, "line", sign == "F" ? 4 : sign == "C" ? 3 : 2)
                    });
                }
                XElement transpose = e.Element("transpose");
                if (transpose != null)
                {
                    _transpose = (int)Number(transpose, "chromatic", 0) + 12 * (int)Number(transpose, "octave-change", 0);
                    _part.WrittenTranspose = -_transpose;
                }
                foreach (XElement details in e.Elements("staff-details"))
                {
                    _part.Capo = (int)Number(details, "capo", _part.Capo);
                    foreach (XElement tuning in details.Elements("staff-tuning"))
                    {
                        string step = Text(tuning, "tuning-step");
                        if (step.Length != 1 || !int.TryParse((string)tuning.Attribute("line"), out int line)) continue;
                        _tuning[line] = new Spelling(step[0], (int)Number(tuning, "tuning-alter", 0), (int)Number(tuning, "tuning-octave", 3)).Pitch;
                    }
                }
            }

            void ReadNote(XElement e)
            {
                // Cue notes show what somebody else plays.
                if (e.Element("cue") != null) return;
                bool chord = e.Element("chord") != null, grace = e.Element("grace") != null;
                int start = chord ? _chordStart : Now;
                _chordStart = start;
                int duration = grace ? 0 : _measureStart +
                    (int)Math.Round((chord ? start - _measureStart : _position) + Number(e, "duration", 0) * Song.TicksPerQuarter / _divisions) - start;
                int voice = Math.Max(1, (int)Number(e, "voice", 1)), staff = Math.Max(1, (int)Number(e, "staff", 1));
                NoteValue? value = ReadValue(e);

                if (e.Element("rest") != null)
                {
                    _part.Rests.Add(new Rest { Start = start, Duration = duration, Voice = voice, Staff = staff, Value = value });
                    return;
                }

                var note = new Note
                {
                    Start = start, Duration = duration, IsGrace = grace, Voice = voice, Staff = staff, Value = value,
                    Velocity = (int)Math.Round(Parse((string)e.Attribute("dynamics"), _velocity / 0.9) * 0.9),
                    TiedFromPrevious = e.Elements("tie").Any(t => (string)t.Attribute("type") == "stop")
                };

                XElement pitch = e.Element("pitch"), unpitched = e.Element("unpitched");
                if (pitch != null && Text(pitch, "step").Length == 1)
                {
                    var spelling = new Spelling(Text(pitch, "step")[0], (int)Math.Round(Number(pitch, "alter", 0)), (int)Number(pitch, "octave", 4));
                    note.Spelling = spelling;
                    note.Pitch = spelling.Pitch + _transpose;
                }
                else if (unpitched != null)
                {
                    _part.IsPercussion = true;
                    string id = (string)e.Element("instrument")?.Attribute("id") ?? "";
                    note.Pitch = _drums.TryGetValue(id, out int drum) ? drum : _drums.Count > 0 ? _drums.Values.First() : 38;
                    if (Text(unpitched, "display-step").Length == 1)
                        note.Spelling = new Spelling(Text(unpitched, "display-step")[0], 0, (int)Number(unpitched, "display-octave", 4));
                }
                else return;

                string head = Text(e, "notehead");
                if (head == "x" && !_part.IsPercussion) note.Techniques |= Technique.Dead;
                if ((string)e.Element("notehead")?.Attribute("parentheses") == "yes") note.Techniques |= Technique.Ghost;
                foreach (XElement notations in e.Elements("notations")) ReadNotations(notations, note);
                foreach (XElement lyric in e.Elements("lyric")) ReadLyric(lyric, start);
                _part.Notes.Add(note);
            }

            static NoteValue? ReadValue(XElement e)
            {
                int denominator;
                switch (Text(e, "type"))
                {
                    case "breve": denominator = 0; break;
                    case "whole": denominator = 1; break;
                    case "half": denominator = 2; break;
                    case "quarter": denominator = 4; break;
                    case "eighth": denominator = 8; break;
                    case "16th": denominator = 16; break;
                    case "32nd": denominator = 32; break;
                    case "64th": denominator = 64; break;
                    case "128th": denominator = 128; break;
                    default: return null;
                }
                XElement tuplet = e.Element("time-modification");
                return new NoteValue(denominator, e.Elements("dot").Count(),
                    Math.Max(1, (int)Number(tuplet, "actual-notes", 1)), Math.Max(1, (int)Number(tuplet, "normal-notes", 1)));
            }

            void ReadNotations(XElement notations, Note note)
            {
                foreach (XElement e in notations.Elements().Concat(notations.Elements("technical").Elements())
                             .Concat(notations.Elements("articulations").Elements()).Concat(notations.Elements("ornaments").Elements()))
                {
                    bool starts = (string)e.Attribute("type") == "start";
                    switch (e.Name.LocalName)
                    {
                        case "string": note.String = Math.Max(0, (int)Parse(e.Value, 0)); break;
                        case "fret": note.Fret = Math.Max(0, (int)Parse(e.Value, 0)); break;
                        case "fingering": note.LeftFinger = int.TryParse(e.Value.Trim(), out int finger) && finger >= 1 && finger <= 4 ? finger : note.LeftFinger; break;
                        case "hammer-on":
                        case "pull-off": if (starts) note.Techniques |= Technique.HammerOrPullToNext; break;
                        case "slide":
                        case "glissando": if (starts) note.Techniques |= Technique.SlideToNext; break;
                        case "scoop":
                        case "plop": note.Techniques |= Technique.SlideIn; break;
                        case "falloff":
                        case "doit": note.Techniques |= Technique.SlideOut; break;
                        case "harmonic": note.Techniques |= Technique.Harmonic; break;
                        case "tap": note.Techniques |= Technique.Tapped; break;
                        case "staccato": note.Techniques |= Technique.Staccato; break;
                        case "accent":
                        case "strong-accent": note.Techniques |= Technique.Accent; break;
                        case "trill-mark": note.Techniques |= Technique.Trill; break;
                        case "tremolo": note.Techniques |= Technique.TremoloPicking; break;
                        case "wavy-line": if (starts) note.Techniques |= Technique.Vibrato; break;
                        case "arpeggiate": note.Techniques |= (string)e.Attribute("direction") == "down" ? Technique.StrumUp : Technique.StrumDown; break;
                        case "bend":
                            float to = (float)Number(e, "bend-alter", 0);
                            note.Bend ??= new List<BendPoint> { new BendPoint(0f, e.Element("pre-bend") != null ? to : 0f) };
                            note.Bend.Add(new BendPoint(1f, e.Element("release") != null ? 0f : to));
                            break;
                    }
                }
                // Several bends on one note follow each other evenly.
                if (note.Bend != null)
                    for (int i = 0; i < note.Bend.Count; i++)
                        note.Bend[i] = new BendPoint(i / (note.Bend.Count - 1f), note.Bend[i].Semitones);
            }

            void ReadLyric(XElement e, int tick)
            {
                string text = string.Concat(e.Elements().Where(x => x.Name.LocalName == "text" || x.Name.LocalName == "elision").Select(x => x.Value));
                if (text.Trim().Length == 0) return;
                string syllabic = Text(e, "syllabic");
                _part.Lyrics.Add(new Lyric
                {
                    Tick = tick, Text = text.Trim(), Hyphen = syllabic == "begin" || syllabic == "middle",
                    Verse = int.TryParse((string)e.Attribute("number"), out int verse) ? verse : 1
                });
            }

            void ReadHarmony(XElement e)
            {
                string root = Text(e.Element("root"), "root-step");
                if (root.Length == 0) return;
                XElement kind = e.Element("kind");
                string name = root + Accidental(Number(e.Element("root"), "root-alter", 0)) + ((string)kind?.Attribute("text") ?? KindName(kind?.Value.Trim()));
                foreach (XElement degree in e.Elements("degree"))
                    if (Text(degree, "degree-type") == "add") name += "add" + Accidental(Number(degree, "degree-alter", 0)) + Text(degree, "degree-value");
                string bass = Text(e.Element("bass"), "bass-step");
                if (bass.Length > 0) name += "/" + bass + Accidental(Number(e.Element("bass"), "bass-alter", 0));
                if (kind?.Value.Trim() == "none") name = "N.C.";

                var chord = new ChordMark { Tick = Now + (int)Math.Round(Number(e, "offset", 0) * Song.TicksPerQuarter / _divisions), Name = name };
                XElement frame = e.Element("frame");
                if (frame != null)
                {
                    chord.Frets = Enumerable.Repeat(-1, Math.Max(1, Math.Min(12, (int)Number(frame, "frame-strings", 6)))).ToArray();
                    foreach (XElement dot in frame.Elements("frame-note"))
                    {
                        int line = (int)Number(dot, "string", 0);
                        if (line >= 1 && line <= chord.Frets.Length) chord.Frets[line - 1] = (int)Number(dot, "fret", 0);
                    }
                }
                _part.Chords.Add(chord);
            }

            static string Accidental(double alter) => alter > 0 ? "#" : alter < 0 ? "b" : "";

            static string KindName(string kind)
            {
                switch (kind)
                {
                    case "minor": return "m";
                    case "augmented": return "aug";
                    case "diminished": return "dim";
                    case "dominant": return "7";
                    case "major-seventh": return "maj7";
                    case "minor-seventh": return "m7";
                    case "diminished-seventh": return "dim7";
                    case "half-diminished": return "m7b5";
                    case "augmented-seventh": return "aug7";
                    case "major-minor": return "m(maj7)";
                    case "major-sixth": return "6";
                    case "minor-sixth": return "m6";
                    case "dominant-ninth": return "9";
                    case "major-ninth": return "maj9";
                    case "minor-ninth": return "m9";
                    case "dominant-11th": return "11";
                    case "dominant-13th": return "13";
                    case "suspended-second": return "sus2";
                    case "suspended-fourth": return "sus4";
                    case "power": return "5";
                    default: return "";
                }
            }

            void ReadDirection(XElement e)
            {
                int tick = Now + (int)Math.Round(Number(e, "offset", 0) * Song.TicksPerQuarter / _divisions);
                bool hasTempo = e.Element("sound")?.Attribute("tempo") != null;
                foreach (XElement type in e.Elements("direction-type"))
                {
                    XElement dynamics = type.Element("dynamics")?.Elements().FirstOrDefault(), metronome = type.Element("metronome");
                    if (dynamics != null) _velocity = Velocity(dynamics.Name.LocalName, _velocity);
                    if (metronome != null && !hasTempo && _isFirst)
                    {
                        double perMinute = Number(metronome, "per-minute", 0);
                        double unit = Text(metronome, "beat-unit") == "half" ? 2 : Text(metronome, "beat-unit") == "eighth" ? 0.5 : 1;
                        if (metronome.Element("beat-unit-dot") != null) unit *= 1.5;
                        if (perMinute > 0) _song.Tempos.Add(new TempoChange(tick, perMinute * unit));
                    }
                }
                foreach (XElement sound in e.Elements("sound")) ReadSound(sound, tick);
            }

            void ReadSound(XElement sound, int tick)
            {
                double tempo = Parse((string)sound.Attribute("tempo"), 0);
                if (tempo > 0) _song.Tempos.Add(new TempoChange(tick, tempo));
                double dynamics = Parse((string)sound.Attribute("dynamics"), 0);
                if (dynamics > 0) _velocity = (int)Math.Round(dynamics * 0.9); // A percentage of MIDI velocity 90.
            }

            static int Velocity(string mark, int unknown)
            {
                switch (mark)
                {
                    case "ppp": return 16;
                    case "pp": return 33;
                    case "p": return 49;
                    case "mp": return 64;
                    case "mf": return 80;
                    case "f": return 96;
                    case "ff": return 112;
                    case "fff": return 126;
                    default: return unknown;
                }
            }
        }
    }
}
