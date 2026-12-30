using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarAR.Songs
{
    /// <summary>
    /// Guitar Pro 3, 4 and 5. The format was never published. The layout here follows what the open
    /// source readers alphaTab and PyGuitarPro have documented. Every field must be read, even unused
    /// ones, because nothing in the file says where the next one starts.
    /// </summary>
    sealed class GuitarProBinaryImporter
    {
        readonly byte[] _data;
        readonly Song _song = new Song { Format = SongFormat.GuitarPro };
        readonly List<(int program, int volume, int pan)> _channels = new List<(int, int, int)>();
        readonly List<(int bar, string text)> _lyrics = new List<(int, string)>();
        readonly Dictionary<int, (MeasureMarks marks, Jump jump)> _directions = new Dictionary<int, (MeasureMarks, Jump)>();
        int _position, _version, _lyricsTrack = -1;
        bool _tripletFeel;

        public GuitarProBinaryImporter(byte[] data) => _data = data;

        /// <summary>What the last note on each string was, which is what a tied note continues.</summary>
        sealed class PartState
        {
            public Part Part;
            public readonly Dictionary<(int voice, int line), Note> Last = new Dictionary<(int, int), Note>();
            public readonly int[] Velocity = { 95, 95 };
        }

        public Song Read()
        {
            string version = FixedText(30);
            int dot = version.IndexOf('.');
            if (dot < 1 || !int.TryParse(version.Substring(dot - 1, 1), out int major) || !int.TryParse(version.Substring(dot + 1, 2), out int minor) || major < 3 || major > 5)
                throw new SongImportException("This is an older Guitar Pro file. Open it in Guitar Pro and save it again.");
            _version = major * 100 + minor;

            _song.Title = LongText();
            _song.Subtitle = LongText();
            _song.Artist = LongText();
            _song.Album = LongText();
            _song.Lyricist = LongText();
            _song.Composer = _version >= 500 ? LongText() : _song.Lyricist;
            _song.Copyright = LongText();
            LongText(); // Who wrote the tab
            LongText(); // Instructions
            for (int i = Count(1000); i > 0; i--) LongText();

            if (_version < 500) _tripletFeel = Byte() != 0;
            if (_version >= 400)
            {
                _lyricsTrack = Int() - 1;
                for (int i = 0; i < 5; i++) _lyrics.Add((Int() - 1, Text(Int())));
            }
            if (_version >= 510) Skip(19); // Master volume and equaliser
            if (_version >= 500)
            {
                Skip(30); // Page layout
                for (int i = 0; i < 11; i++) PaddedText();
            }
            int tempo = Int();
            if (tempo > 0) _song.Tempos.Add(new TempoChange(0, tempo));
            if (_version >= 510) Byte();
            Int(); // Key
            if (_version >= 400) Byte(); // Octave

            for (int i = 0; i < 64; i++)
            {
                _channels.Add((Int(), Byte(), Byte()));
                Skip(6);
            }
            if (_version >= 500) ReadDirections();

            int bars = Count(5000), tracks = Count(200);
            ReadMeasures(bars);
            var parts = new List<PartState>();
            for (int i = 0; i < tracks; i++) parts.Add(ReadTrack());

            foreach (Measure measure in _song.Measures)
            {
                foreach (PartState part in parts)
                {
                    if (_version >= 500) Byte();
                    for (int voice = 0; voice < (_version >= 500 ? 2 : 1); voice++) ReadVoice(part, measure, voice);
                }
            }

            if (_lyricsTrack >= 0 && _lyricsTrack < parts.Count)
                for (int i = 0; i < _lyrics.Count; i++)
                    if (_lyrics[i].bar >= 0 && _lyrics[i].bar < bars)
                        GuitarProLyrics.Add(_song.Parts[_lyricsTrack], _lyrics[i].text, _song.Measures[_lyrics[i].bar].Start, i + 1);
            return _song;
        }

        void ReadDirections()
        {
            var targets = new[] { MeasureMarks.Coda, MeasureMarks.DoubleCoda, MeasureMarks.Segno, MeasureMarks.SegnoSegno, MeasureMarks.Fine };
            foreach (MeasureMarks mark in targets) Direction(mark, Jump.None);
            // Each jump comes plain, to the coda, to the double coda, and to the end mark.
            foreach (Jump jump in new[] { Jump.DaCapo, Jump.DalSegno, Jump.DalSegnoSegno })
                for (int i = 0; i < 4; i++) Direction(MeasureMarks.None, jump);
            Direction(MeasureMarks.ToCoda, Jump.None);
            Direction(MeasureMarks.ToDoubleCoda, Jump.None);
            Skip(4);
        }

        void Direction(MeasureMarks mark, Jump jump)
        {
            int bar = Short() - 1;
            if (bar < 0) return;
            _directions.TryGetValue(bar, out var existing);
            _directions[bar] = (existing.marks | mark, jump == Jump.None ? existing.jump : jump);
        }

        void ReadMeasures(int count)
        {
            var previous = new Measure();
            int start = 0;
            for (int i = 0; i < count; i++)
            {
                int flags = Byte();
                var m = new Measure { Start = start, Beats = previous.Beats, BeatUnit = previous.BeatUnit, Fifths = previous.Fifths, IsMinor = previous.IsMinor };
                if ((flags & 0x01) != 0) m.Beats = Byte();
                if ((flags & 0x02) != 0) m.BeatUnit = Byte();
                if (m.Beats == 0 || m.BeatUnit == 0) throw new SongImportException("This Guitar Pro file is damaged and can't be read.");
                m.RepeatStart = (flags & 0x04) != 0;
                if ((flags & 0x08) != 0) m.RepeatPlays = Byte() + (_version >= 500 ? 0 : 1);
                if ((flags & 0x10) != 0 && _version < 500)
                {
                    // Older files say up to which time an ending is played. Earlier endings take theirs first.
                    int upTo = Byte(), taken = 0;
                    for (int j = i - 1; j >= 0; j--)
                    {
                        Measure other = _song.Measures[j];
                        if (other.RepeatPlays > 0 && j != i - 1 && _song.Measures[j + 1].Endings == 0) break;
                        taken |= other.Endings;
                        if (other.RepeatStart) break;
                    }
                    for (int j = 0; j < Math.Min(upTo, 8); j++) m.Endings |= 1 << j & ~taken;
                }
                if ((flags & 0x20) != 0)
                {
                    m.Section = PaddedText();
                    Skip(4); // Colour
                }
                if ((flags & 0x40) != 0)
                {
                    m.Fifths = SignedByte();
                    m.IsMinor = Byte() == 1;
                }
                if (_version >= 500)
                {
                    if ((flags & 0x03) != 0) Skip(4); // Beam groups
                    m.Endings = Byte();
                    int feel = Byte();
                    m.Swing = feel == 1 ? Swing.Eighths : feel == 2 ? Swing.Sixteenths : Swing.None;
                    Byte();
                }
                else if (_tripletFeel) m.Swing = Swing.Eighths;

                if (_directions.TryGetValue(i, out var direction)) (m.Marks, m.Jump) = direction;
                m.Length = Song.TicksPerQuarter * 4 / m.BeatUnit * m.Beats;
                start = checked(start + m.Length);
                _song.Measures.Add(m);
                previous = m;
            }
            GuitarProLyrics.SpreadEndings(_song.Measures);
        }

        PartState ReadTrack()
        {
            int flags = Byte();
            var part = new Part { Name = FixedText(40), IsPercussion = (flags & 1) != 0 };
            int strings = Int();
            for (int i = 0; i < 7; i++)
            {
                int pitch = Int();
                if (i < strings) part.Tuning.Add(pitch);
            }
            int channel = (Int() - 1) * 16 + Int() - 1;
            Skip(8); // Effect channel, and number of frets
            part.Capo = Int();
            Skip(4); // Colour
            if (channel >= 0 && channel < _channels.Count)
            {
                var (program, volume, pan) = _channels[channel];
                part.Program = part.IsPercussion ? 0 : program;
                part.Volume = Math.Min(1f, volume / 16f);
                part.Pan = Math.Max(-1f, Math.Min(1f, (pan - 8) / 8f));
            }
            if (_version >= 500)
            {
                Skip(5); // Display options, automatic accents, sound bank and "human playing"
                Skip(12);
                Skip(12);
                Skip(16); // Realistic Sound Engine instrument
                if (_version >= 510)
                {
                    Skip(4); // Equaliser
                    PaddedText();
                    PaddedText();
                }
            }
            bool bass = part.Tuning.Count > 0 && part.Tuning[part.Tuning.Count - 1] < 35;
            part.Clefs.Add(part.IsPercussion ? new ClefChange { Sign = 'P' } : bass ? new ClefChange { Sign = 'F', Line = 4 } : new ClefChange());
            if (!part.IsPercussion && part.Program >= 24 && part.Program <= 39) part.WrittenTranspose = 12;
            _song.Parts.Add(part);
            return new PartState { Part = part };
        }

        void ReadVoice(PartState state, Measure measure, int voice)
        {
            double position = measure.Start;
            for (int i = Count(1000); i > 0; i--) position += ReadBeat(state, voice, position);
        }

        /// <returns>The length of the beat in ticks.</returns>
        double ReadBeat(PartState state, int voice, double position)
        {
            Part part = state.Part;
            int flags = Byte();
            int kind = (flags & 0x40) != 0 ? Byte() : -1; // 0 is empty, 2 a rest
            int power = SignedByte();
            int tupletNotes = 1, tupletSpace = 1;
            if ((flags & 0x20) != 0)
            {
                int tuplet = Int();
                if (tuplet == 3) (tupletNotes, tupletSpace) = (3, 2);
                else if (tuplet >= 5 && tuplet <= 7) (tupletNotes, tupletSpace) = (tuplet, 4);
                else if (tuplet >= 9 && tuplet <= 13) (tupletNotes, tupletSpace) = (tuplet, 8);
            }
            var value = new NoteValue(power >= -2 && power <= 5 ? 1 << (power + 2) : 4, flags & 1, tupletNotes, tupletSpace);
            int start = (int)Math.Round(position), duration = (int)Math.Round(position + value.Ticks) - start;

            if ((flags & 0x02) != 0) ReadChord(part, start);
            if ((flags & 0x04) != 0) LongText(); // Free text above the beat
            Technique shared = (flags & 0x08) != 0 ? ReadBeatEffects() : Technique.None;
            if ((flags & 0x10) != 0) ReadMixChange(part, start);

            int stringFlags = Byte(), before = part.Notes.Count;
            for (int line = 1; line <= 7; line++)
                if ((stringFlags & 1 << (7 - line)) != 0 && line <= part.Tuning.Count)
                    ReadNote(state, line, voice, start, duration, value, shared);

            if (part.Notes.Count == before && kind != 0)
                part.Rests.Add(new Rest { Start = start, Duration = duration, Value = value, Voice = voice + 1 });
            if (_version >= 500 && (Short() & 0x800) != 0) Byte();
            return value.Ticks;
        }

        void ReadChord(Part part, int tick)
        {
            string name;
            int strings;
            if (_version >= 500)
            {
                Skip(17);
                name = FixedText(21);
                Skip(4);
                Int(); // First fret of the diagram
                strings = 7;
            }
            else if (Byte() != 0)
            {
                Skip(_version >= 400 ? 16 : 25);
                name = FixedText(_version >= 400 ? 21 : 34);
                if (_version >= 400) Skip(4);
                Int();
                strings = _version >= 400 ? 7 : 6;
            }
            else
            {
                name = PaddedText();
                int count = Int() > 0 ? _version >= 406 ? 7 : 6 : 0;
                AddChord(part, tick, name, count);
                return;
            }
            AddChord(part, tick, name, strings);
            Skip(_version >= 400 ? 32 : 36); // Barres and fingering
        }

        void AddChord(Part part, int tick, string name, int strings)
        {
            var frets = new List<int>();
            for (int i = 0; i < strings; i++)
            {
                int fret = Int();
                if (i < part.Tuning.Count) frets.Add(fret);
            }
            if (name.Trim().Length > 0)
                part.Chords.Add(new ChordMark { Tick = tick, Name = name.Trim(), Frets = frets.Any(f => f >= 0) ? frets.ToArray() : null });
        }

        /// <returns>Effects that apply to every note of the beat.</returns>
        Technique ReadBeatEffects()
        {
            var result = Technique.None;
            int flags = Byte(), flags2 = _version >= 400 ? Byte() : 0;
            if ((flags & 0x02) != 0) result |= Technique.Vibrato;
            if ((flags & 0x20) != 0)
            {
                if (SignedByte() == 1) result |= Technique.Tapped;
                if (_version < 400) Skip(4);
            }
            if ((flags2 & 0x04) != 0) ReadBend(); // Tremolo bar
            if ((flags & 0x40) != 0)
            {
                int first = Byte(), second = Byte();
                (int up, int down) = _version >= 500 ? (first, second) : (second, first);
                result |= up > 0 ? Technique.StrumUp : down > 0 ? Technique.StrumDown : Technique.None;
            }
            if ((flags2 & 0x02) != 0) Byte(); // Direction of the pick
            if (_version < 400)
            {
                if ((flags & 0x01) != 0) result |= Technique.Vibrato;
                if ((flags & 0x0C) != 0) result |= Technique.Harmonic;
            }
            return result;
        }

        void ReadMixChange(Part part, int tick)
        {
            int program = SignedByte();
            if (_version >= 500) Skip(16);
            var values = new int[6];
            for (int i = 0; i < 6; i++) values[i] = SignedByte();
            if (_version >= 500) PaddedText();
            int tempo = Int();
            foreach (int value in values)
                if (value >= 0) Byte(); // How long the change takes
            if (tempo >= 0)
            {
                Byte();
                if (_version >= 510) Byte();
                if (tempo > 0) _song.Tempos.Add(new TempoChange(tick, tempo));
            }
            if (_version >= 400) Byte();
            if (_version >= 500) Byte();
            if (_version >= 510)
            {
                PaddedText();
                PaddedText();
            }
            if (program < 0 || part.IsPercussion) return;
            if (tick == 0) part.Program = program;
            else part.ProgramChanges.Add(new ProgramChange(tick, program));
        }

        void ReadNote(PartState state, int line, int voice, int start, int duration, NoteValue value, Technique shared)
        {
            Part part = state.Part;
            int flags = Byte();
            bool hasFret = (flags & 0x20) != 0;
            int kind = hasFret ? Byte() : 0; // 2 is tied, 3 dead
            if ((flags & 0x01) != 0 && _version < 500) Skip(2);
            if ((flags & 0x10) != 0) state.Velocity[voice] = 15 + 16 * (SignedByte() - 1);
            int fret = hasFret ? SignedByte() : 0;
            var note = new Note
            {
                Start = start, Duration = duration, Value = value, Voice = voice + 1, Velocity = state.Velocity[voice],
                Techniques = shared, TiedFromPrevious = kind == 2
            };
            if ((flags & 0x80) != 0)
            {
                int finger = SignedByte();
                note.LeftFinger = finger == 0 ? 5 : finger >= 1 && finger <= 4 ? finger : 0;
                Byte();
            }
            if (_version >= 500)
            {
                if ((flags & 0x01) != 0) Skip(8);
                Byte();
            }
            if ((flags & 0x42) != 0) note.Techniques |= Technique.Accent;
            if ((flags & 0x04) != 0) note.Techniques |= Technique.Ghost;
            if (kind == 3 || (fret < 0 && !part.IsPercussion)) note.Techniques |= Technique.Dead;

            // The fret of a tied note can be left over from an edit. The note it continues is what counts.
            if (note.TiedFromPrevious)
            {
                if (state.Last.TryGetValue((voice, line), out Note last)) fret = part.IsPercussion ? last.Pitch : last.Fret;
                else note.TiedFromPrevious = false;
            }
            Place(part, note, line, Math.Max(0, fret));
            if ((flags & 0x08) != 0) ReadNoteEffects(part, note, line);
            if (!hasFret) return;
            part.Notes.Add(note);
            state.Last[(voice, line)] = note;
        }

        static void Place(Part part, Note note, int line, int fret)
        {
            if (part.IsPercussion)
            {
                note.Pitch = fret; // The drum is stored where the fret would be.
                return;
            }
            note.String = line;
            note.Fret = fret;
            note.Pitch = part.Tuning[line - 1] + part.Capo + fret;
        }

        void ReadNoteEffects(Part part, Note note, int line)
        {
            int flags = Byte(), flags2 = _version >= 400 ? Byte() : 0;
            if ((flags & 0x01) != 0) note.Bend = ReadBend();
            if ((flags & 0x10) != 0)
            {
                var grace = new Note { Start = note.Start, IsGrace = true, Voice = note.Voice };
                int fret = SignedByte();
                grace.Velocity = 15 + 16 * (SignedByte() - 1);
                int transition = SignedByte();
                if (transition == 1) grace.Techniques |= Technique.SlideToNext;
                if (transition == 3) grace.Techniques |= Technique.HammerOrPullToNext;
                Byte(); // Duration
                if ((_version >= 500 && (Byte() & 1) != 0) || fret < 0) grace.Techniques |= Technique.Dead;
                Place(part, grace, line, Math.Max(0, fret));
                part.Notes.Add(grace);
            }
            if ((flags2 & 0x04) != 0)
            {
                Byte();
                note.Techniques |= Technique.TremoloPicking;
            }
            if ((flags2 & 0x08) != 0)
            {
                int slide = SignedByte();
                if (_version >= 500)
                {
                    if ((slide & 3) != 0) note.Techniques |= Technique.SlideToNext;
                    if ((slide & 12) != 0) note.Techniques |= Technique.SlideOut;
                    if ((slide & 48) != 0) note.Techniques |= Technique.SlideIn;
                }
                else note.Techniques |= slide < 0 ? Technique.SlideIn : slide > 2 ? Technique.SlideOut : slide > 0 ? Technique.SlideToNext : 0;
            }
            else if (_version < 400 && (flags & 0x04) != 0) note.Techniques |= Technique.SlideToNext;
            if ((flags2 & 0x10) != 0)
            {
                int harmonic = Byte();
                if (_version >= 500) Skip(harmonic == 2 ? 3 : harmonic == 3 ? 1 : 0);
                note.Techniques |= Technique.Harmonic;
            }
            if ((flags2 & 0x20) != 0)
            {
                Skip(2);
                note.Techniques |= Technique.Trill;
            }
            if ((flags & 0x02) != 0) note.Techniques |= Technique.HammerOrPullToNext;
            if ((flags & 0x08) != 0) note.Techniques |= Technique.LetRing;
            if ((flags2 & 0x01) != 0) note.Techniques |= Technique.Staccato;
            if ((flags2 & 0x02) != 0) note.Techniques |= Technique.PalmMute;
            if ((flags2 & 0x40) != 0) note.Techniques |= Technique.Vibrato;
        }

        List<BendPoint> ReadBend()
        {
            Skip(5); // A name and height for the shape that the points below describe exactly
            var points = new List<BendPoint>();
            for (int i = Count(1000); i > 0; i--)
            {
                points.Add(new BendPoint(Int() / 60f, Int() / 50f)); // 100 is a whole tone
                Byte();
            }
            return points.Count > 0 ? points : null;
        }

        int Byte() => _data[_position++];
        int SignedByte() => (sbyte)_data[_position++];

        int Short()
        {
            _position += 2;
            return BitConverter.ToInt16(_data, _position - 2);
        }

        int Int()
        {
            _position += 4;
            return BitConverter.ToInt32(_data, _position - 4);
        }

        /// <summary>A number of things that follow. A wild value means that reading went wrong.</summary>
        int Count(int most)
        {
            int value = Int();
            return value < 0 || value > most ? throw new SongImportException("This Guitar Pro file is damaged and can't be read.") : value;
        }

        void Skip(int bytes) => _position += bytes;

        string Text(int length)
        {
            if (length < 0 || length > _data.Length - _position) throw new SongImportException("This Guitar Pro file is damaged and can't be read.");
            _position += length;
            return new string(_data.Skip(_position - length).Take(length).Select(b => (char)b).ToArray());
        }

        /// <summary>A length byte, then a field that always has the same size.</summary>
        string FixedText(int size)
        {
            int length = Math.Min(Byte(), size), start = _position;
            string text = Text(length);
            _position = start + size;
            return text;
        }

        string LongText()
        {
            Skip(4);
            return Text(Byte());
        }

        string PaddedText()
        {
            int size = Int();
            Byte();
            return Text(Math.Max(0, size - 1));
        }
    }
}
