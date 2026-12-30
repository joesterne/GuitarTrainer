using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarAR.Songs
{
    /// <summary>
    /// Standard MIDI files. They hold performances, not notation: note values, rests and spellings are
    /// unknown, and times are exactly as recorded.
    /// </summary>
    sealed class MidiImporter
    {
        readonly byte[] _data;
        readonly Song _song = new Song { Format = SongFormat.Midi };
        readonly List<(int tick, int beats, int unit)> _times = new List<(int, int, int)>();
        readonly List<(int tick, int fifths, bool minor)> _keys = new List<(int, int, bool)>();
        readonly List<(int tick, string text)> _markers = new List<(int, string)>();
        int _position, _division, _lastTick;

        public MidiImporter(byte[] data) => _data = data;

        sealed class Track
        {
            public string Name = "";
            public readonly Dictionary<int, Part> Channels = new Dictionary<int, Part>();
            public readonly List<Lyric> Lyrics = new List<Lyric>();
        }

        public Song Read()
        {
            // Some files are wrapped in a RIFF container.
            if (_data[0] == 'R')
            {
                _position = 0;
                while (_position + 4 < _data.Length && !(_data[_position] == 'M' && _data[_position + 1] == 'T' && _data[_position + 2] == 'h' && _data[_position + 3] == 'd')) _position++;
            }
            _position += 4;
            int headerEnd = Int(4) + _position;
            int format = Int(2);
            Int(2); // The track count is often wrong, so read to the end instead.
            _division = Int(2);
            if (format == 2) throw new SongImportException("This kind of MIDI file holds separate patterns, not one song.");
            if ((_division & 0x8000) != 0) throw new SongImportException("This MIDI file is timed for film, without beats, so it can't be shown as music.");
            if (_division == 0) throw new SongImportException("This MIDI file has no timing.");
            _position = headerEnd;

            var tracks = new List<Track>();
            while (_position + 8 <= _data.Length)
            {
                bool isTrack = _data[_position] == 'M' && _data[_position + 1] == 'T' && _data[_position + 2] == 'r' && _data[_position + 3] == 'k';
                _position += 4;
                int length = Int(4);
                int end = length < 0 || length > _data.Length - _position ? _data.Length : _position + length;
                if (isTrack) tracks.Add(ReadTrack(end));
                _position = end;
            }

            foreach (Track track in tracks) AddParts(track);
            // The first track's name is by custom the song's, if that track plays nothing itself.
            if (tracks.Count > 1 && tracks[0].Channels.Values.All(p => p.Notes.Count == 0)) _song.Title = tracks[0].Name;
            List<Lyric> loose = tracks.Where(t => t.Channels.Values.All(p => p.Notes.Count == 0)).SelectMany(t => t.Lyrics).ToList();
            if (loose.Count > 0 && _song.Parts.Count > 0 && _song.Parts.All(p => p.Lyrics.Count == 0)) _song.Parts[0].Lyrics.AddRange(loose);
            BuildMeasures();
            return _song;
        }

        void AddParts(Track track)
        {
            var used = track.Channels.Where(c => c.Value.Notes.Count > 0).OrderBy(c => c.Key).ToList();
            foreach (var pair in used)
            {
                Part part = pair.Value;
                part.IsPercussion = pair.Key == 9;
                part.Name = used.Count == 1 && track.Name.Length > 0 ? track.Name
                    : part.IsPercussion ? "Drums" : (track.Name + " channel " + (pair.Key + 1)).Trim();
                if (!part.IsPercussion && part.Program >= 24 && part.Program <= 31) part.Tuning.AddRange(FretFinder.StandardTuning);
                if (!part.IsPercussion && part.Program >= 32 && part.Program <= 39) part.Tuning.AddRange(FretFinder.StandardBass);
                part.Clefs.Add(part.IsPercussion ? new ClefChange { Sign = 'P' }
                    : part.Notes.Average(n => n.Pitch) < 57 && !(part.Tuning.Count == 6) ? new ClefChange { Sign = 'F', Line = 4 }
                    : new ClefChange());
                if (part.Tuning.Count > 0) part.WrittenTranspose = 12;
                _song.Parts.Add(part);
            }
            if (used.Count > 0) used[0].Value.Lyrics.AddRange(track.Lyrics);
        }

        Track ReadTrack(int end)
        {
            var track = new Track();
            var sounding = new Dictionary<(int channel, int key), Queue<Note>>();
            long time = 0;
            int status = 0;
            while (_position < end)
            {
                time += Variable();
                int tick = Tick(time);
                int next = _data[_position];
                if (next >= 0x80)
                {
                    status = next;
                    _position++;
                }
                else if (status < 0x80 || status >= 0xF0) throw new SongImportException("This MIDI file is damaged.");

                if (status == 0xFF)
                {
                    int type = Byte(), length = Variable(), start = _position;
                    if (length > end - start) break;
                    if (type == 0x2F)
                    {
                        _lastTick = Math.Max(_lastTick, tick);
                        break;
                    }
                    Meta(track, tick, type, length);
                    _position = start + length;
                    status = 0;
                    continue;
                }
                if (status == 0xF0 || status == 0xF7)
                {
                    int length = Variable();
                    if (length > end - _position) break;
                    _position += length;
                    status = 0;
                    continue;
                }
                if (status > 0xF0) throw new SongImportException("This MIDI file is damaged.");

                int channel = status & 15, first = Byte();
                int second = (status & 0xE0) == 0xC0 ? 0 : Byte();
                if (!track.Channels.TryGetValue(channel, out Part part)) track.Channels[channel] = part = new Part();
                switch (status >> 4)
                {
                    case 9 when second > 0:
                        var note = new Note { Start = tick, Pitch = first, Velocity = second, Duration = -1 };
                        part.Notes.Add(note);
                        if (!sounding.TryGetValue((channel, first), out Queue<Note> queue)) sounding[(channel, first)] = queue = new Queue<Note>();
                        queue.Enqueue(note);
                        break;
                    case 8:
                    case 9:
                        if (sounding.TryGetValue((channel, first), out Queue<Note> held) && held.Count > 0)
                        {
                            Note off = held.Dequeue();
                            off.Duration = Math.Max(1, tick - off.Start);
                            _lastTick = Math.Max(_lastTick, tick);
                        }
                        break;
                    case 0xB:
                        if (first == 7) part.Volume = second / 127f;
                        if (first == 10) part.Pan = Math.Max(-1f, (second - 64) / 63f);
                        break;
                    case 0xC:
                        if (part.Notes.Count == 0) part.Program = first;
                        else part.ProgramChanges.Add(new ProgramChange(tick, first));
                        break;
                }
            }

            // Notes that are never switched off get a quarter note.
            foreach (Note stuck in sounding.Values.SelectMany(q => q))
            {
                stuck.Duration = Song.TicksPerQuarter;
                _lastTick = Math.Max(_lastTick, stuck.End);
            }
            return track;
        }

        void Meta(Track track, int tick, int type, int length)
        {
            switch (type)
            {
                case 0x03 when track.Name.Length == 0: track.Name = Text(length).Trim(); break;
                case 0x02 when _song.Copyright.Length == 0: _song.Copyright = Text(length).Trim(); break;
                case 0x05:
                    string text = Text(length).Trim('\r', '\n', '/', '\\');
                    if (text.Trim().Length > 0)
                        track.Lyrics.Add(new Lyric { Tick = tick, Text = text.Trim().TrimEnd('-'), Hyphen = text.TrimEnd().EndsWith("-", StringComparison.Ordinal) });
                    break;
                case 0x06: _markers.Add((tick, Text(length).Trim())); break;
                case 0x51 when length == 3:
                    int microseconds = Int(3);
                    if (microseconds > 0) _song.Tempos.Add(new TempoChange(tick, 60000000.0 / microseconds));
                    break;
                case 0x58 when length >= 2:
                    int beats = Byte(), power = Byte();
                    if (beats > 0 && power <= 6) _times.Add((tick, beats, 1 << power));
                    break;
                case 0x59 when length >= 2: _keys.Add((tick, Math.Max(-7, Math.Min(7, (int)(sbyte)Byte())), Byte() == 1)); break;
            }
        }

        void BuildMeasures()
        {
            _times.Sort((a, b) => a.tick.CompareTo(b.tick));
            _keys.Sort((a, b) => a.tick.CompareTo(b.tick));
            int start = 0, beats = 4, unit = 4, fifths = 0, nextTime = 0, nextKey = 0;
            bool minor = false;
            do
            {
                for (; nextTime < _times.Count && _times[nextTime].tick <= start; nextTime++) (_, beats, unit) = _times[nextTime];
                for (; nextKey < _keys.Count && _keys[nextKey].tick <= start; nextKey++) (_, fifths, minor) = _keys[nextKey];
                int length = Song.TicksPerQuarter * 4 / unit * beats;
                // A new time signature always starts a new measure, even in the middle of one.
                if (nextTime < _times.Count && _times[nextTime].tick < start + length) length = _times[nextTime].tick - start;
                _song.Measures.Add(new Measure { Start = start, Length = length, Beats = beats, BeatUnit = unit, Fifths = fifths, IsMinor = minor });
                start += length;
                if (_song.Measures.Count > 20000) throw new SongImportException("This MIDI file is too long to be a song.");
            } while (start < _lastTick);

            foreach (var (tick, text) in _markers)
                if (text.Length > 0) _song.Measures[_song.MeasureIndexAt(tick)].Section ??= text;
        }

        int Tick(long time)
        {
            long tick = (time * Song.TicksPerQuarter + _division / 2) / _division;
            if (tick > int.MaxValue / 2) throw new SongImportException("This MIDI file is too long to be a song.");
            return (int)tick;
        }

        int Byte() => _data[_position++];

        int Int(int bytes)
        {
            int value = 0;
            for (int i = 0; i < bytes; i++) value = value << 8 | Byte();
            return value;
        }

        int Variable()
        {
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                int b = Byte();
                value = value << 7 | b & 127;
                if (b < 128) return value;
            }
            throw new SongImportException("This MIDI file is damaged.");
        }

        /// <summary>UTF-8 if it is valid, otherwise Latin-1, which older programs used.</summary>
        string Text(int length)
        {
            try { return new System.Text.UTF8Encoding(false, true).GetString(_data, _position, length).Trim('\0'); }
            catch (ArgumentException) { return new string(_data.Skip(_position).Take(length).Select(b => (char)b).ToArray()).Trim('\0'); }
        }
    }
}
