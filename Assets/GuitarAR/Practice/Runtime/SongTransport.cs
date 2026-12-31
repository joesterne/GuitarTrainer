using System;
using System.Collections.Generic;

namespace GuitarAR.Practice
{
    public readonly struct TimedClick
    {
        public TimedClick(double time, Accent accent)
        {
            Time = time;
            Accent = accent;
        }

        /// <summary>When it should sound, on the clock that was given to the transport.</summary>
        public double Time { get; }
        public Accent Accent { get; }
    }

    /// <summary>
    /// Where the music is right now. It turns a clock into a position in a section, at any speed, round
    /// and round if looped, and can be held at a note until the player gets there.
    ///
    /// Positions are seconds at the written tempo from the start of the section, and keep growing with each
    /// time round: the second pass starts at <see cref="PracticeSection.Length"/>. They are negative
    /// during a count-in. Anything that follows the music, such as the sheet music or a backing band, can read
    /// <see cref="Current"/>.
    /// </summary>
    public sealed class SongTransport
    {
        /// <summary>The music being practised, playing or paused. Null if there is none.</summary>
        public static SongTransport Current { get; private set; }

        IReadOnlyList<Click> _countIn = Array.Empty<Click>();
        double _anchorTime, _anchorPosition, _pausedAt;
        int _nextCountIn, _nextClick;

        public SongTransport(PracticeSection section, bool loop, double speed)
        {
            if (speed <= 0) throw new ArgumentOutOfRangeException(nameof(speed));
            Section = section;
            Loop = loop;
            Speed = speed;
        }

        public PracticeSection Section { get; }
        public bool Loop { get; }
        /// <summary>1 is the written tempo.</summary>
        public double Speed { get; }
        public bool IsRunning { get; private set; }
        /// <summary>Where the music starts after the count-in.</summary>
        public double StartedAt { get; private set; }
        public double End => Loop ? double.PositiveInfinity : Section.Length;
        /// <summary>The music doesn't go past this position. Infinite when nothing holds it.</summary>
        public double Hold { get; set; } = double.PositiveInfinity;

        /// <summary>Raised when the position changed by itself, so sounds that were planned ahead are wrong.</summary>
        public event Action Jumped;

        public void MakeCurrent() => Current = this;

        public void Release()
        {
            if (Current == this) Current = null;
        }

        /// <param name="ready">Least time in seconds before the first note, for getting both hands on the guitar.</param>
        public void Start(double now, int bar, double ready = 0)
        {
            StartedAt = _anchorPosition = Section.StartOf(bar);
            _countIn = Section.CountIn(bar);
            _anchorTime = now + Math.Max(ready, (StartedAt - _countIn[0].At) / Speed + 0.1);
            _nextCountIn = _nextClick = 0;
            while (_nextClick < Section.Clicks.Count && Section.Clicks[_nextClick].At < StartedAt - 1e-6) _nextClick++;
            Hold = double.PositiveInfinity;
            IsRunning = true;
        }

        public void Pause(double now)
        {
            if (!IsRunning) return;
            _pausedAt = Position(now);
            IsRunning = false;
        }

        double Unheld(double now) => _anchorPosition + (now - _anchorTime) * Speed;

        public double Position(double now) => IsRunning ? Math.Min(Math.Min(Unheld(now), Hold), End) : _pausedAt;

        /// <summary>When a position is reached if nothing holds the music up.</summary>
        public double TimeOf(double position) => _anchorTime + (position - _anchorPosition) / Speed;

        public bool IsHeld(double now) => IsRunning && Unheld(now) > Hold;
        public bool IsCountingIn(double now) => IsRunning && Unheld(now) < StartedAt;
        public bool IsAtEnd(double now) => IsRunning && !Loop && Position(now) >= End;

        /// <summary>How many times round, from 0.</summary>
        public int PassOf(double position) => position <= 0 || !Loop ? 0 : (int)Math.Floor(position / Section.Length + 1e-9);

        /// <summary>The played bar and the written position where the music is.</summary>
        public (int bar, int tick) Locate(double now)
        {
            double position = Math.Max(StartedAt, Position(now));
            return Section.Locate(position - PassOf(position) * Section.Length);
        }

        /// <summary>Lets the music carry on as if it had reached this position at that time.</summary>
        public void MoveTo(double position, double time)
        {
            _anchorPosition = position;
            _anchorTime = time;
            Jumped?.Invoke();
        }

        /// <summary>
        /// The clicks that fall before now + ahead and were not handed out yet. Clicks after a held note come
        /// once it is released.
        /// </summary>
        public void TakeClicks(double now, double ahead, List<TimedClick> into)
        {
            if (!IsRunning) return;
            double limit = Math.Min(Unheld(now + ahead), Hold + 1e-6);
            for (; _nextCountIn < _countIn.Count && _countIn[_nextCountIn].At <= limit; _nextCountIn++) Add(_countIn[_nextCountIn].At, _countIn[_nextCountIn].Accent);

            int count = Section.Clicks.Count;
            if (count == 0) return;
            for (; Loop || _nextClick < count; _nextClick++)
            {
                Click click = Section.Clicks[_nextClick % count];
                double position = _nextClick / count * Section.Length + click.At;
                if (position > limit) break;
                Add(position, click.Accent);
            }

            void Add(double position, Accent accent)
            {
                double time = TimeOf(position);
                // After a held note or a hiccup, clicks whose time has gone by would all sound at once.
                if (time > now - 0.03) into.Add(new TimedClick(time, accent));
            }
        }

#if UNITY_EDITOR
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Current = null;
#endif
    }
}
