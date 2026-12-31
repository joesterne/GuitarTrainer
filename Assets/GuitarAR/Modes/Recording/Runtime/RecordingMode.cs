using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GuitarAR.Hands;
using GuitarAR.Takes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Recording
{
    /// <summary>
    /// Records the guitar's sound together with both hands, keeps the takes on the device, and plays them
    /// back with the giant hands repeating what was played.
    /// </summary>
    public sealed class RecordingMode : PracticeMode
    {
        enum Phase { Idle, Recording, Busy, Replaying }

        [SerializeField] Transform panel, banner;
        [SerializeField] TMP_Text bannerText, status, page, time;
        [SerializeField] TakePlayer player;
        [SerializeField] AudioSource ticks;
        [SerializeField] Button[] rows;
        [SerializeField] Button previous, next, record, play, stop, back, forward, earlier, later, delete;
        [SerializeField] RectTransform progress;

        const string DelayKey = "GuitarAR.Recording.SoundDelay";
        // Others measured 83 to 116 ms for the microphone of a Quest 3. The buttons correct what is left.
        const float UsualDelay = 0.1f, DelayStep = 0.02f, MostDelay = 0.5f;
        const float SoundPatience = 8f, GuitarPatience = 8f, JumpSeconds = 5f, SureSeconds = 4f;
        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f), Red = new Color(0.62f, 0.20f, 0.16f);

        List<TakeInfo> _takes = new List<TakeInfo>();
        TakeInfo _chosen;
        int _page, _lastTick;
        Phase _phase;
        TakeRecorder _recorder;
        IDisposable _sound;
        GiantHandStage _stage;
        Pose _seat;
        IHandPoseSource _liveHands;
        AudioClip _tick;
        float _waited, _sureUntil;

        internal TakePlayer Player => player;
        internal bool IsReplaying => _phase == Phase.Replaying;
        int Pages => Mathf.Max(1, Mathf.CeilToInt(_takes.Count / (float)rows.Length));

        static float SoundDelay
        {
            get => PlayerPrefs.GetFloat(DelayKey, Application.isEditor ? 0f : UsualDelay);
            set => PlayerPrefs.SetFloat(DelayKey, value);
        }

        protected override void OnEnter()
        {
            _stage = FindAnyObjectByType<GiantHandStage>();
            Place();
            _tick = MakeTick();
            for (int i = 0; i < rows.Length; i++)
            {
                int row = i;
                rows[i].onClick.AddListener(() => Choose(_page * rows.Length + row));
            }
            previous.onClick.AddListener(() => Turn(-1));
            next.onClick.AddListener(() => Turn(1));
            record.onClick.AddListener(PressRecord);
            play.onClick.AddListener(PressPlay);
            stop.onClick.AddListener(() => { StopReplay(); Refresh(); });
            back.onClick.AddListener(() => Jump(-JumpSeconds));
            forward.onClick.AddListener(() => Jump(JumpSeconds));
            earlier.onClick.AddListener(() => ShiftHands(-DelayStep));
            later.onClick.AddListener(() => ShiftHands(DelayStep));
            delete.onClick.AddListener(PressDelete);
            player.Ended += OnEnded;

            LoadList();
            Say(_takes.Count == 0 ? "Press <b>Record</b>, and play after three ticks." : "Press <b>Record</b>, or choose a take.");
            Refresh();
        }

        protected override void OnExit()
        {
            // Closing the mode must not throw away what was just played.
            if (_phase == Phase.Recording) FinishRecording();
            StopReplay();
            player.Ended -= OnEnded;
            Destroy(_tick);
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused || Context == null) return;
            if (_phase == Phase.Recording)
            {
                // Asking for the microphone can pause the app too. Then there is nothing to save yet.
                if (_recorder.Now != TakeRecorder.Step.WaitingForSound) FinishRecording();
            }
            else if (player.IsPlaying) player.Pause();
            Refresh();
        }

        void Place()
        {
            Transform head = Context.Head;
            Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
            Quaternion ahead = Quaternion.LookRotation(facing);
            // Right of the Songs panel, so that a song can be chosen and seen while recording.
            panel.position = head.position + ahead * new Vector3(0.47f, -0.18f, 0.40f);
            panel.rotation = Quaternion.LookRotation(panel.position - head.position);
            // Above the giant hands, where the player looks while playing.
            banner.position = head.position + ahead * new Vector3(0f, 0.84f, 2.4f);
            banner.rotation = Quaternion.LookRotation(banner.position - head.position);
            _seat = new Pose(head.position + ahead * new Vector3(0f, -0.4f, 0.3f), ahead);
        }

        /// <summary>Where the middle of the hands belongs. The giant hands are placed around the same spot.</summary>
        Pose Home() => _stage != null && _stage.IsPlaced ? _stage.PlaySpace : _seat;

        // ---- Recording ----

        void PressRecord()
        {
            if (_phase == Phase.Recording)
            {
                FinishRecording();
                return;
            }
            if (_phase == Phase.Busy) return;
            StopReplay();
            _recorder = new TakeRecorder();
            _sound = Context.Microphone.Listen(OnSound);
            Context.Hands.FrameUpdated += OnHands;
            _waited = 0f;
            _lastTick = 0;
            _phase = Phase.Recording;
            Say("Get ready.");
            Refresh();
        }

        void OnSound(float[] samples, int rate) => _recorder.AddSound(samples, rate, Time.realtimeSinceStartupAsDouble);

        void OnHands() => _recorder.AddHands(Context.Hands.GetRaw(Side.Left), Context.Hands.GetRaw(Side.Right), Time.realtimeSinceStartupAsDouble);

        void StopListening()
        {
            _sound?.Dispose();
            _sound = null;
            Context.Hands.FrameUpdated -= OnHands;
        }

        void FollowRecording()
        {
            switch (_recorder.Now)
            {
                case TakeRecorder.Step.WaitingForSound:
                    _waited += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                    if (_waited > SoundPatience) CancelRecording("No sound from the microphone. Allow it for this app, check that it isn't muted, and press <b>Record</b> again.");
                    break;
                case TakeRecorder.Step.CountingIn:
                    int left = Mathf.CeilToInt(_recorder.CountIn);
                    if (left != _lastTick && left > 0) ticks.PlayOneShot(_tick);
                    _lastTick = left;
                    Announce(left > 0 ? left.ToString() : "Play");
                    break;
                case TakeRecorder.Step.Recording:
                    bool deaf = !_recorder.GuitarHeard && _recorder.Seconds > GuitarPatience;
                    Announce(deaf ? "Recording, but no guitar heard" : $"<color=#FF6A5A>Recording</color>  {Clock(_recorder.Seconds)}");
                    Say(deaf ? "Recording, but no guitar stands out from the room's noise. Play louder or move closer."
                        : "Recording. It ends by itself after six seconds of silence.");
                    break;
                case TakeRecorder.Step.Finished:
                    FinishRecording();
                    break;
            }
        }

        void CancelRecording(string message)
        {
            StopListening();
            _recorder = null;
            _phase = Phase.Idle;
            Say(message);
            Refresh();
        }

        async void FinishRecording()
        {
            StopListening();
            TakeRecorder recorder = _recorder;
            _recorder = null;
            _phase = Phase.Busy;
            Say("Saving.");
            Refresh();

            Pose home = Home();
            float delay = SoundDelay;
            DateTime now = DateTime.Now;
            string folder = TakeLibrary.Folder;    // The first use needs the main thread.
            Exception problem = null;
            Take take = await Task.Run(() =>
            {
                Take made = recorder.Finish(home, delay, now);
                try { if (made != null) TakeLibrary.Save(made); }
                catch (Exception e) { problem = e; }
                return made;
            });
            if (problem != null) Debug.LogWarning($"The take could not be saved in {folder}: {problem}");
            if (this == null) return;              // Closed in the meantime. The take is saved all the same.

            _phase = Phase.Idle;
            if (take == null) Say("Stopped before the recording began.");
            else
            {
                Open(take);
                _page = 0;
                LoadList();
                Say(problem != null ? "The take couldn't be saved. The headset's storage may be full. You can still play it until you close this."
                    : take.Info.guitarHeard ? "Saved. Press <b>Play</b> to see and hear it."
                    : "Saved, but no guitar stood out from the room's noise. Play louder or move closer next time.");
            }
            Refresh();
        }

        // ---- Takes ----

        void LoadList()
        {
            try { _takes = TakeLibrary.List(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("The takes can't be listed: " + e);
                Say("The app can't open its folder of takes.");
            }
            _page = Mathf.Clamp(_page, 0, Pages - 1);
        }

        void Turn(int by)
        {
            _page = Mathf.Clamp(_page + by, 0, Pages - 1);
            Refresh();
        }

        void Open(Take take)
        {
            player.Open(take);
            _chosen = take?.Info;
        }

        async void Choose(int index)
        {
            if (index >= _takes.Count || _phase == Phase.Recording || _phase == Phase.Busy) return;
            StopReplay();
            TakeInfo info = _takes[index];
            Open(null);
            _chosen = info;
            _phase = Phase.Busy;
            Say("Opening.");
            Refresh();

            Take take = null;
            try { take = await Task.Run(() => TakeLibrary.Load(info)); }
            catch (Exception e) { Debug.LogWarning($"The take in {info.Folder} can't be opened: {e}"); }
            if (this == null) return;
            _phase = Phase.Idle;
            if (take != null) Open(take);
            Say(take != null ? "Press <b>Play</b>. The giant hands show what you played." : "This take is damaged and can't be played.");
            Refresh();
        }

        void PressDelete()
        {
            if (_chosen?.Folder == null || _phase == Phase.Busy) return;
            if (Time.unscaledTime > _sureUntil)
            {
                _sureUntil = Time.unscaledTime + SureSeconds;
                Say($"Delete the take of {Name(_chosen)} for good? Press the button again.");
                Refresh();
                return;
            }
            _sureUntil = 0f;
            StopReplay();
            try
            {
                TakeLibrary.Delete(_chosen);
                Say("Deleted.");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("The take can't be deleted: " + e);
                Say("The take couldn't be deleted.");
            }
            Open(null);
            LoadList();
            Refresh();
        }

        // ---- Replaying ----

        void PressPlay()
        {
            if (player.Take == null || _phase == Phase.Recording || _phase == Phase.Busy) return;
            if (player.IsPlaying) player.Pause();
            else
            {
                if (_phase != Phase.Replaying)
                {
                    _liveHands = Context.Hands.Source;
                    Context.Hands.Source = new TakeHands(player, Home);
                    _phase = Phase.Replaying;
                }
                player.Play();
            }
            Say(player.IsPlaying ? "The giant hands show the take, not your own hands." : "Paused. <b>Stop</b> gives the giant hands back to you.");
            Refresh();
        }

        void StopReplay()
        {
            if (_phase != Phase.Replaying) return;
            player.Pause();
            player.Seek(0.0);
            Context.Hands.Source = _liveHands;
            _liveHands = null;
            _phase = Phase.Idle;
            Say("The giant hands follow you again.");
        }

        void OnEnded()
        {
            StopReplay();
            Refresh();
        }

        void Jump(float seconds)
        {
            player.Seek(player.Position + seconds);
            ShowTime();
        }

        void ShiftHands(float by)
        {
            if (player.Take == null) return;
            TakeInfo info = player.Take.Info;
            info.soundDelay = Mathf.Clamp(info.soundDelay + by, -MostDelay, MostDelay);
            SoundDelay = info.soundDelay;
            Say($"Hands and sound are now {info.soundDelay * 1000f:0} ms apart, also in new takes.");
            if (info.Folder == null) return;
            try { TakeLibrary.SaveInfo(info); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("The take's timing can't be saved: " + e);
            }
        }

        // ---- Showing ----

        void Update()
        {
            if (Context == null) return;
            if (_phase == Phase.Recording) FollowRecording();
            bool announcing = _phase == Phase.Recording && _recorder.Now != TakeRecorder.Step.WaitingForSound;
            if (_phase == Phase.Replaying) Announce($"Replay  {Clock(player.Position)}{(player.IsPlaying ? "" : "  paused")}");
            banner.gameObject.SetActive(announcing || _phase == Phase.Replaying);
            if (_sureUntil > 0f && Time.unscaledTime > _sureUntil)
            {
                _sureUntil = 0f;
                Say("Not deleted.");
                Refresh();
            }
            ShowTime();
        }

        void ShowTime()
        {
            double length = player.Take?.Seconds ?? 0.0;
            time.text = length > 0.0 ? $"{Clock(player.Position)} of {Clock(length)}" : "";
            progress.anchorMax = new Vector2(length > 0.0 ? (float)(player.Position / length) : 0f, 1f);
        }

        internal void Refresh()
        {
            bool recording = _phase == Phase.Recording, free = !recording && _phase != Phase.Busy, open = free && player.Take != null;
            for (int i = 0; i < rows.Length; i++)
            {
                int index = _page * rows.Length + i;
                bool used = index < _takes.Count;
                rows[i].gameObject.SetActive(used);
                if (!used) continue;
                rows[i].interactable = free;
                rows[i].image.color = _takes[index].id == _chosen?.id ? On : Off;
                rows[i].GetComponentInChildren<TMP_Text>().text = $"{Name(_takes[index])}<pos=78%>{Clock(_takes[index].seconds)}";
            }
            previous.interactable = _page > 0;
            next.interactable = _page < Pages - 1;
            page.text = _takes.Count == 0 ? "No takes yet" : $"{_page + 1} of {Pages}";

            record.interactable = recording || free;
            record.image.color = recording ? Red : Off;
            Label(record, recording ? "Finish" : "Record");
            play.interactable = back.interactable = forward.interactable = earlier.interactable = later.interactable = open;
            play.image.color = player.IsPlaying ? On : Off;
            Label(play, player.IsPlaying ? "Pause" : "Play");
            stop.interactable = _phase == Phase.Replaying;
            delete.interactable = free && _chosen?.Folder != null;
            delete.image.color = _sureUntil > 0f ? Red : Off;
            Label(delete, _sureUntil > 0f ? "Really delete" : "Delete");
        }

        void Say(string message) => status.text = message;
        void Announce(string message) => bannerText.text = message;
        static void Label(Button button, string text) => button.GetComponentInChildren<TMP_Text>().text = text;
        static string Clock(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
        static string Name(TakeInfo take) => $"{take.RecordedAt:d MMM}, {take.RecordedAt:t}";

        static AudioClip MakeTick()
        {
            const int rate = 48000, length = rate / 25;
            var samples = new float[length];
            for (int i = 0; i < length; i++)
                samples[i] = 0.4f * Mathf.Sin(2f * Mathf.PI * 1500f * i / rate) * Mathf.Exp(-i / (rate * 0.006f));
            AudioClip clip = AudioClip.Create("Tick", length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
