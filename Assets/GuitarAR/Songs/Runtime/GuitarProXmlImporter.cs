using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace GuitarAR.Songs
{
    /// <summary>
    /// The XML inside Guitar Pro 6, 7 and 8 files. Bars, voices, beats, notes and rhythms are separate
    /// lists that refer to each other by number.
    /// </summary>
    sealed class GuitarProXmlImporter
    {
        /// <summary>Guitar Pro 6 names drums by element and variation. These are their General MIDI drums.</summary>
        static readonly int[][] Drums =
        {
            new[] { 35, 35, 35 }, new[] { 38, 38, 37 }, new[] { 56, 56, 56 }, new[] { 56, 56, 56 }, new[] { 56, 56, 56 },
            new[] { 43, 43, 43 }, new[] { 45, 45, 45 }, new[] { 47, 47, 47 }, new[] { 48, 48, 48 }, new[] { 50, 50, 50 },
            new[] { 42, 46, 46 }, new[] { 44, 44, 44 }, new[] { 57, 57, 57 }, new[] { 49, 49, 49 }, new[] { 55, 55, 55 },
            new[] { 51, 59, 53 }, new[] { 52, 52, 52 }
        };

        readonly XElement _root;
        readonly Song _song = new Song { Format = SongFormat.GuitarPro };
        readonly Dictionary<string, XElement> _bars, _voices, _beats, _notes, _rhythms;

        /// <summary>One staff of a track. Bars are listed per staff.</summary>
        sealed class Staff
        {
            public Track Track;
            public int Number;
            public List<int> Tuning = new List<int>();
            public string Clef = "";
        }

        sealed class Track
        {
            public Part Part;
            public readonly List<Staff> Staves = new List<Staff>();
            public readonly List<int> Articulations = new List<int>();
            public readonly Dictionary<string, ChordMark> Chords = new Dictionary<string, ChordMark>();
            public readonly List<(int bar, string text)> Lyrics = new List<(int, string)>();
        }

        public GuitarProXmlImporter(XElement root)
        {
            _root = root;
            _bars = Index("Bars");
            _voices = Index("Voices");
            _beats = Index("Beats");
            _notes = Index("Notes");
            _rhythms = Index("Rhythms");
        }

        Dictionary<string, XElement> Index(string list) =>
            _root.Element(list)?.Elements().GroupBy(e => (string)e.Attribute("id") ?? "").ToDictionary(g => g.Key, g => g.Last())
            ?? new Dictionary<string, XElement>();

        public Song Read()
        {
            XElement score = _root.Element("Score");
            _song.Title = Text(score, "Title");
            _song.Subtitle = Text(score, "SubTitle");
            _song.Artist = Text(score, "Artist");
            _song.Album = Text(score, "Album");
            string both = Text(score, "WordsAndMusic");
            _song.Lyricist = Text(score, "Words").Length > 0 ? Text(score, "Words") : both;
            _song.Composer = Text(score, "Music").Length > 0 ? Text(score, "Music") : both;
            _song.Copyright = Text(score, "Copyright");

            XElement master = _root.Element("MasterTrack");
            var byId = _root.Element("Tracks")?.Elements("Track").GroupBy(t => (string)t.Attribute("id") ?? "").ToDictionary(g => g.Key, g => g.First())
                       ?? new Dictionary<string, XElement>();
            List<string> order = Words(Text(master, "Tracks")).Where(byId.ContainsKey).ToList();
            List<Track> tracks = (order.Count > 0 ? order : byId.Keys.ToList()).Select(id => ReadTrack(byId[id])).ToList();
            List<Staff> staves = tracks.SelectMany(t => t.Staves).ToList();

            List<XElement> masterBars = _root.Element("MasterBars")?.Elements("MasterBar").ToList() ?? new List<XElement>();
            int start = 0;
            Measure previous = null;
            for (int i = 0; i < masterBars.Count; i++)
            {
                Measure measure = ReadMeasure(masterBars[i], previous, start);
                string[] ids = Words(Text(masterBars[i], "Bars"));
                double filled = 0;
                for (int s = 0; s < staves.Count && s < ids.Length; s++)
                    if (_bars.TryGetValue(ids[s], out XElement bar)) filled = Math.Max(filled, ReadBar(bar, staves[s], start));
                if (i == 0 && master?.Element("Anacrusis") != null && filled > 0 && filled < measure.Length)
                {
                    measure.Length = (int)Math.Round(filled);
                    measure.IsPickup = true;
                }
                _song.Measures.Add(measure);
                start = checked(start + measure.Length);
                previous = measure;
            }
            GuitarProLyrics.SpreadEndings(_song.Measures);
            ReadTempos(master);

            foreach (Track track in tracks)
                for (int i = 0; i < track.Lyrics.Count; i++)
                    if (track.Lyrics[i].bar >= 0 && track.Lyrics[i].bar < _song.Measures.Count)
                        GuitarProLyrics.Add(track.Part, track.Lyrics[i].text, _song.Measures[track.Lyrics[i].bar].Start, i + 1);
            return _song;
        }

        Track ReadTrack(XElement xml)
        {
            var part = new Part { Name = Text(xml, "Name") };
            var track = new Track { Part = part };

            // Guitar Pro 7 describes each staff. Guitar Pro 6 has one description for the track.
            List<XElement> properties = xml.Element("Staves")?.Elements("Staff").Select(s => s.Element("Properties")).ToList();
            if (properties == null || properties.Count == 0) properties = new List<XElement> { xml.Element("Properties") };
            string instrument = (string)xml.Element("Instrument")?.Attribute("ref") ?? "";
            if (properties.Count == 1 && (instrument.EndsWith("-gs", StringComparison.Ordinal) || instrument.EndsWith("GrandStaff", StringComparison.Ordinal)))
                properties.Add(properties[0]);
            foreach (XElement p in properties)
            {
                var staff = new Staff { Track = track, Number = track.Staves.Count + 1 };
                // Pitches run from the lowest string to the highest.
                staff.Tuning.AddRange(Words(Text(Property(p, "Tuning"), "Pitches")).Select(w => Whole(w, 0)).Reverse());
                track.Staves.Add(staff);
                part.Capo = Math.Max(part.Capo, Whole(Text(Property(p, "CapoFret"), "Fret"), 0));
                foreach (string name in new[] { "DiagramCollection", "ChordCollection" }) ReadChords(track, staff, Property(p, name) ?? Property(xml.Element("Properties"), name));
            }
            part.Staves = track.Staves.Count;

            part.IsPercussion = Text(xml.Element("InstrumentSet"), "Type") == "drumKit" ||
                                new[] { "GeneralMidi", "MidiConnection", "MIDISettings" }.Any(n => (string)xml.Element(n)?.Attribute("table") == "Percussion");
            string program = Text(xml.Element("GeneralMidi"), "Program");
            if (program.Length == 0) program = Text(xml.Element("Sounds")?.Element("Sound")?.Element("MIDI"), "Program");
            part.Program = part.IsPercussion ? 0 : Whole(program, 0);
            if (!part.IsPercussion) part.Tuning.AddRange(track.Staves[0].Tuning);

            foreach (XElement articulation in xml.Element("InstrumentSet")?.Descendants("Articulation") ?? Enumerable.Empty<XElement>())
                track.Articulations.Add(Whole(Text(articulation, "OutputMidiNumber"), 38));

            XElement transpose = xml.Element("Transpose"), sounding = xml.Element("PartSounding");
            part.WrittenTranspose = -(transpose != null
                ? Whole(Text(transpose, "Octave"), 0) * 12 + Whole(Text(transpose, "Chromatic"), 0)
                : Whole(Text(sounding, "TranspositionPitch"), 0));

            string[] strip = Words(Text(xml.Element("RSE")?.Element("ChannelStrip"), "Parameters"));
            if (strip.Length > 12)
            {
                part.Pan = Math.Max(-1f, Math.Min(1f, (float)Real(strip[11], 0.5) * 2f - 1f));
                part.Volume = Math.Max(0f, Math.Min(1f, (float)Real(strip[12], 0.8)));
            }
            foreach (XElement line in xml.Element("Lyrics")?.Elements("Line") ?? Enumerable.Empty<XElement>())
                track.Lyrics.Add((Whole(Text(line, "Offset"), 0), Text(line, "Text")));

            _song.Parts.Add(part);
            return track;
        }

        static void ReadChords(Track track, Staff staff, XElement collection)
        {
            foreach (XElement item in collection?.Element("Items")?.Elements("Item") ?? Enumerable.Empty<XElement>())
            {
                var chord = new ChordMark { Name = (string)item.Attribute("name") ?? "" };
                XElement diagram = item.Element("Diagram");
                int strings = Whole((string)diagram?.Attribute("stringCount"), staff.Tuning.Count), below = Whole((string)diagram?.Attribute("baseFret"), 0);
                if (diagram != null && strings > 0 && strings <= 12)
                {
                    chord.Frets = Enumerable.Repeat(-1, strings).ToArray();
                    foreach (XElement fret in diagram.Elements("Fret"))
                    {
                        int line = strings - 1 - Whole((string)fret.Attribute("string"), -1), value = Whole((string)fret.Attribute("fret"), 0);
                        if (line >= 0 && line < strings) chord.Frets[line] = value == 0 ? 0 : below + value;
                    }
                }
                track.Chords[(string)item.Attribute("id") ?? ""] = chord;
            }
        }

        static Measure ReadMeasure(XElement xml, Measure previous, int start)
        {
            var m = new Measure { Start = start, Fifths = previous?.Fifths ?? 0, IsMinor = previous?.IsMinor ?? false };
            string[] time = Text(xml, "Time").Split('/');
            if (time.Length == 2)
            {
                m.Beats = Math.Max(1, Whole(time[0], 4));
                m.BeatUnit = Math.Max(1, Whole(time[1], 4));
            }
            m.Length = Song.TicksPerQuarter * 4 / m.BeatUnit * m.Beats;
            XElement key = xml.Element("Key"), repeat = xml.Element("Repeat"), section = xml.Element("Section");
            if (key != null)
            {
                m.Fifths = Whole(Text(key, "AccidentalCount"), 0);
                m.IsMinor = Text(key, "Mode").Equals("minor", StringComparison.OrdinalIgnoreCase);
            }
            if (section != null)
            {
                string name = (Text(section, "Letter") + " " + Text(section, "Text")).Trim();
                if (name.Length > 0) m.Section = name;
            }
            m.RepeatStart = IsTrue(repeat, "start");
            if (IsTrue(repeat, "end")) m.RepeatPlays = Math.Max(1, Whole((string)repeat.Attribute("count"), 2));
            foreach (string ending in Words(Text(xml, "AlternateEndings")))
            {
                int number = Whole(ending, 0);
                if (number > 0 && number <= 30) m.Endings |= 1 << (number - 1);
            }
            string feel = Text(xml, "TripletFeel");
            m.Swing = feel == "Triplet8th" ? Swing.Eighths : feel == "Triplet16th" ? Swing.Sixteenths : Swing.None;

            foreach (XElement direction in xml.Element("Directions")?.Elements() ?? Enumerable.Empty<XElement>())
            {
                string name = direction.Value.Trim();
                if (direction.Name.LocalName == "Target")
                {
                    m.Marks |= name == "Coda" ? MeasureMarks.Coda : name == "DoubleCoda" ? MeasureMarks.DoubleCoda : name == "Segno" ? MeasureMarks.Segno
                        : name == "SegnoSegno" ? MeasureMarks.SegnoSegno : name == "Fine" ? MeasureMarks.Fine : MeasureMarks.None;
                }
                else if (name == "DaCoda") m.Marks |= MeasureMarks.ToCoda;
                else if (name == "DaDoubleCoda") m.Marks |= MeasureMarks.ToDoubleCoda;
                else if (name.StartsWith("DaCapo", StringComparison.Ordinal)) m.Jump = Jump.DaCapo;
                else if (name.StartsWith("DaSegnoSegno", StringComparison.Ordinal)) m.Jump = Jump.DalSegnoSegno;
                else if (name.StartsWith("DaSegno", StringComparison.Ordinal)) m.Jump = Jump.DalSegno;
            }
            return m;
        }

        void ReadTempos(XElement master)
        {
            foreach (XElement automation in master?.Element("Automations")?.Elements("Automation") ?? Enumerable.Empty<XElement>())
            {
                string[] value = Words(Text(automation, "Value"));
                int bar = Whole(Text(automation, "Bar"), 0);
                if (Text(automation, "Type") != "Tempo" || value.Length == 0 || bar < 0 || bar >= _song.Measures.Count) continue;
                // The second number is the note that the tempo counts.
                var units = new[] { 1, 0.5, 1, 1.5, 2, 3 };
                int unit = value.Length > 1 ? Whole(value[1], 2) : 2;
                Measure m = _song.Measures[bar];
                double position = Math.Max(0, Math.Min(1, Real(Text(automation, "Position"), 0)));
                _song.Tempos.Add(new TempoChange(m.Start + (int)Math.Round(position * m.Length), Real(value[0], 120) * (unit > 0 && unit < units.Length ? units[unit] : 1)));
            }
            _song.Tempos.Sort((a, b) => a.Tick.CompareTo(b.Tick));
        }

        /// <returns>How much of the bar its longest voice fills, in ticks.</returns>
        double ReadBar(XElement bar, Staff staff, int start)
        {
            string clef = Text(bar, "Clef");
            if (clef.Length > 0 && clef != staff.Clef)
            {
                staff.Clef = clef;
                bool drums = clef == "Neutral" || clef == "P" || clef.Length != 2;
                staff.Track.Part.Clefs.Add(new ClefChange { Tick = start, Staff = staff.Number, Sign = drums ? 'P' : clef[0], Line = drums ? 3 : clef[1] - '0' });
            }

            double longest = 0;
            string[] voices = Words(Text(bar, "Voices"));
            for (int v = 0; v < voices.Length; v++)
            {
                if (!_voices.TryGetValue(voices[v], out XElement voice)) continue;
                double position = 0;
                foreach (string id in Words(Text(voice, "Beats")))
                    if (_beats.TryGetValue(id, out XElement beat)) position += ReadBeat(beat, staff, v + 1, start + position);
                longest = Math.Max(longest, position);
            }
            return longest;
        }

        double ReadBeat(XElement beat, Staff staff, int voice, double position)
        {
            Part part = staff.Track.Part;
            bool grace = beat.Element("GraceNotes") != null;
            NoteValue value = _rhythms.TryGetValue((string)beat.Element("Rhythm")?.Attribute("ref") ?? "", out XElement rhythm) ? ReadRhythm(rhythm) : new NoteValue(4);
            double length = grace ? 0 : value.Ticks;
            int start = (int)Math.Round(position), duration = (int)Math.Round(position + length) - start;

            if (staff.Track.Chords.TryGetValue(Text(beat, "Chord"), out ChordMark chord) && chord.Name.Length > 0)
                part.Chords.Add(new ChordMark { Tick = start, Name = chord.Name, Frets = chord.Frets });

            var shared = Technique.None;
            XElement properties = beat.Element("Properties"), brush = Property(properties, "Brush"), arpeggio = beat.Element("Arpeggio");
            string stroke = brush != null ? Text(brush, "Direction") : arpeggio?.Value.Trim();
            if (stroke != null) shared |= stroke == "Up" ? Technique.StrumUp : Technique.StrumDown;
            if (beat.Element("Tremolo") != null) shared |= Technique.TremoloPicking;
            if (Property(properties, "VibratoWTremBar") != null) shared |= Technique.Vibrato;

            string[] notes = Words(Text(beat, "Notes"));
            foreach (string id in notes)
            {
                if (!_notes.TryGetValue(id, out XElement xml)) continue;
                Note note = ReadNote(xml, staff);
                note.Start = start;
                note.Duration = duration;
                note.IsGrace = grace;
                note.Value = value;
                note.Voice = voice;
                note.Techniques |= shared;
                note.Velocity = Velocity(Text(beat, "Dynamic"));
                part.Notes.Add(note);
            }
            if (notes.Length == 0 && !grace) part.Rests.Add(new Rest { Start = start, Duration = duration, Value = value, Voice = voice, Staff = staff.Number });

            List<string> words = beat.Element("Lyrics")?.Elements("Line").Select(l => l.Value.Trim()).ToList();
            for (int i = 0; words != null && i < words.Count; i++)
                if (words[i].Length > 0) part.Lyrics.Add(new Lyric { Tick = start, Text = words[i].TrimEnd('-'), Hyphen = words[i].EndsWith("-", StringComparison.Ordinal), Verse = i + 1 });
            return length;
        }

        static NoteValue ReadRhythm(XElement rhythm)
        {
            int denominator;
            switch (Text(rhythm, "NoteValue"))
            {
                case "DoubleWhole": denominator = 0; break;
                case "Whole": denominator = 1; break;
                case "Half": denominator = 2; break;
                case "Eighth": denominator = 8; break;
                case "16th": denominator = 16; break;
                case "32nd": denominator = 32; break;
                case "64th": denominator = 64; break;
                case "128th": denominator = 128; break;
                case "256th": denominator = 256; break;
                default: denominator = 4; break;
            }
            XElement tuplet = rhythm.Element("PrimaryTuplet");
            return new NoteValue(denominator, Math.Max(0, Math.Min(4, Whole((string)rhythm.Element("AugmentationDot")?.Attribute("count"), 0))),
                Math.Max(1, Whole((string)tuplet?.Attribute("num"), 1)), Math.Max(1, Whole((string)tuplet?.Attribute("den"), 1)));
        }

        static Note ReadNote(XElement xml, Staff staff)
        {
            Part part = staff.Track.Part;
            XElement p = xml.Element("Properties");
            var note = new Note { Staff = staff.Number, TiedFromPrevious = IsTrue(xml.Element("Tie"), "destination") };
            int line = staff.Tuning.Count - Whole(Text(Property(p, "String"), "String"), -1);
            bool hasFret = Property(p, "String") != null && line >= 1 && line <= staff.Tuning.Count;

            if (part.IsPercussion)
            {
                List<int> kit = staff.Track.Articulations;
                int articulation = Whole(Text(xml, "InstrumentArticulation"), -1), element = Whole(Text(Property(p, "Element"), "Element"), -1);
                if (element >= 0 && element < Drums.Length)
                    note.Pitch = Drums[element][Math.Max(0, Math.Min(2, Whole(Text(Property(p, "Variation"), "Variation"), 0)))];
                else note.Pitch = articulation >= 0 && articulation < kit.Count ? kit[articulation] : 38;
            }
            else if (hasFret)
            {
                note.Fret = Math.Max(0, Whole(Text(Property(p, "Fret"), "Fret"), 0));
                // Only the first staff's tuning is the part's, so only there does the string mean anything.
                if (staff.Number == 1) note.String = line;
                note.Pitch = staff.Tuning[line - 1] + part.Capo + note.Fret;
            }
            else if (Property(p, "Midi") != null) note.Pitch = Whole(Text(Property(p, "Midi"), "Number"), -1);
            else note.Pitch = Whole(Text(Property(p, "Octave"), "Number"), 0) * 12 + Whole(Text(Property(p, "Tone"), "Step"), 0);

            XElement written = (Property(p, "TransposedPitch") ?? Property(p, "ConcertPitch"))?.Element("Pitch");
            if (Text(written, "Step").Length == 1)
            {
                string accidental = Text(written, "Accidental");
                int alter = accidental == "x" ? 2 : accidental.Count(c => c == '#') - accidental.Count(c => c == 'b');
                note.Spelling = new Spelling(Text(written, "Step")[0], alter, Whole(Text(written, "Octave"), 4));
            }

            if (Enabled(p, "HopoOrigin")) note.Techniques |= Technique.HammerOrPullToNext;
            if (Enabled(p, "PalmMuted")) note.Techniques |= Technique.PalmMute;
            if (Enabled(p, "Muted")) note.Techniques |= Technique.Dead;
            if (Property(p, "Tapped") != null || Property(p, "LeftHandTapped") != null) note.Techniques |= Technique.Tapped;
            string harmonic = Text(Property(p, "HarmonicType"), "HType");
            if (harmonic.Length > 0 && harmonic != "NoHarmonic") note.Techniques |= Technique.Harmonic;
            int slide = Whole(Text(Property(p, "Slide"), "Flags"), 0);
            if ((slide & 3) != 0) note.Techniques |= Technique.SlideToNext;
            if ((slide & 204) != 0) note.Techniques |= Technique.SlideOut;
            if ((slide & 48) != 0) note.Techniques |= Technique.SlideIn;
            if (xml.Element("LetRing") != null) note.Techniques |= Technique.LetRing;
            if (xml.Element("Vibrato") != null) note.Techniques |= Technique.Vibrato;
            if (xml.Element("Trill") != null) note.Techniques |= Technique.Trill;
            if (xml.Element("AntiAccent") != null) note.Techniques |= Technique.Ghost;
            int accent = Whole(Text(xml, "Accent"), 0);
            if ((accent & 3) != 0) note.Techniques |= Technique.Staccato;
            if ((accent & 12) != 0) note.Techniques |= Technique.Accent;
            note.LeftFinger = "IMACP".IndexOf(Text(xml, "LeftFingering").PadRight(1)[0]) + 1;

            if (Property(p, "Bended") != null)
            {
                float Get(string name, double fallback) => (float)Real(Text(Property(p, name), "Float"), fallback);
                note.Bend = new List<BendPoint> { new BendPoint(Get("BendOriginOffset", 0) / 100f, Get("BendOriginValue", 0) / 50f) };
                if (Property(p, "BendMiddleValue") != null)
                {
                    float middle = Get("BendMiddleValue", 0) / 50f;
                    note.Bend.Add(new BendPoint(Get("BendMiddleOffset1", 50) / 100f, middle));
                    note.Bend.Add(new BendPoint(Get("BendMiddleOffset2", 50) / 100f, middle));
                }
                note.Bend.Add(new BendPoint(Get("BendDestinationOffset", 100) / 100f, Get("BendDestinationValue", 0) / 50f));
            }
            return note;
        }

        static int Velocity(string mark)
        {
            int index = Array.IndexOf(new[] { "PPP", "PP", "P", "MP", "MF", "F", "FF", "FFF" }, mark);
            return index < 0 ? 80 : 15 + 16 * index;
        }

        static XElement Property(XElement properties, string name) =>
            properties?.Elements("Property").FirstOrDefault(p => (string)p.Attribute("name") == name);

        static bool Enabled(XElement properties, string name) => Property(properties, name)?.Element("Enable") != null;

        static bool IsTrue(XElement e, string attribute) => string.Equals((string)e?.Attribute(attribute), "true", StringComparison.OrdinalIgnoreCase);

        static string Text(XElement parent, string name) => parent?.Element(name)?.Value.Trim() ?? "";

        static string[] Words(string text) => text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        static int Whole(string text, int fallback) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : fallback;

        static double Real(string text, double fallback) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;
    }
}
