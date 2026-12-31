using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Amp
{
    /// <summary>
    /// An amp and speaker standing in the room, with a panel of knobs within reach. The headset needs too
    /// long to pass sound from its microphone to its speakers for ordinary playing, so the main way to use
    /// it is to record a phrase that then repeats through the amp. Live playing needs headphones.
    /// </summary>
    public sealed class AmpMode : PracticeMode
    {
        [SerializeField] AmpSpeaker speaker;
        [SerializeField] AmpCabinet cabinet;
        [SerializeField] AmpGrab grab;
        [SerializeField] Transform panel;
        [SerializeField, Tooltip("In the order of Knob.")] AmpKnob[] knobs;
        [SerializeField] Button[] presets;
        [SerializeField, Tooltip("In the order of Speaker.")] Button[] speakers;
        [SerializeField] Button record, play, live, check;
        [SerializeField] TMP_Text status;

        const string SettingsKey = "Amp.Settings", DelayKey = "Amp.Delay";
        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f), Busy = new Color(0.62f, 0.20f, 0.16f);

        AmpSettings _settings;
        Phrase _phrase;
        bool _ownPhrase, _saveNeeded;
        PhraseRecorder _recorder;
        DelayCheck _check;
        AmpSpeaker.Source _wanted;
        float _lookAgain;

        internal AmpSpeaker Speaker => speaker;
        internal AmpGrab Grab => grab;

        protected override void OnEnter()
        {
            Place();
            grab.Head = Context.Head;
            Load();
            Apply();

            for (int i = 0; i < knobs.Length; i++)
            {
                var knob = (Knob)i;
                knobs[i].Turned += value =>
                {
                    _settings[knob] = value;
                    Apply();
                };
            }
            for (int i = 0; i < presets.Length; i++)
            {
                int index = i;
                presets[i].onClick.AddListener(() =>
                {
                    _settings = AmpSettings.Preset(index, _settings.volume);
                    Apply();
                });
            }
            for (int i = 0; i < speakers.Length; i++)
            {
                var kind = (Speaker)i;
                speakers[i].onClick.AddListener(() =>
                {
                    _settings.speaker = kind;
                    Apply();
                });
            }
            record.onClick.AddListener(PressRecord);
            play.onClick.AddListener(PressPlay);
            live.onClick.AddListener(PressLive);
            check.onClick.AddListener(PressCheck);
            speaker.Interrupted += () => Silence("The sound changed to another speaker or headphones. Press the button again.");

            Say("Press <b>Record</b> and play something, or press <b>Play</b> to try the knobs on a short riff.");
            Refresh();
        }

        protected override void OnExit()
        {
            speaker.Stop();
            Save();
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            Save();
            if (speaker.Now == AmpSpeaker.Source.Off && _wanted == AmpSpeaker.Source.Off) return;
            Silence("Paused.");
        }

        void Place()
        {
            Transform head = Context.Head;
            Vector3 facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(head.up, Vector3.up);
            Quaternion ahead = Quaternion.LookRotation(facing);
            // Right of the Songs panel and the guitar, turned towards the player.
            panel.position = head.position + ahead * new Vector3(0.42f, -0.16f, 0.42f);
            panel.rotation = Quaternion.LookRotation(panel.position - head.position);
            // Left of the panel, so that it doesn't hide the amp. The tracking space starts at the floor.
            Vector3 amp = head.position + ahead * new Vector3(0.2f, 0, 1.9f);
            amp.y = head.parent != null ? head.parent.position.y : 0;
            grab.transform.position = amp;
            grab.transform.rotation = AmpGrab.Facing(amp, head.position, ahead);
        }

        // ---- Buttons ----

        void PressRecord()
        {
            if (_recorder != null)
            {
                _recorder.Finish();
                return;
            }
            Want(AmpSpeaker.Source.Recording);
        }

        void PressPlay()
        {
            bool playing = speaker.Now == AmpSpeaker.Source.Phrase;
            Silence("");
            if (!playing) PlayPhrase();
            else Say("Stopped.");
        }

        void PressLive()
        {
            bool playing = speaker.Now == AmpSpeaker.Source.Live || _wanted == AmpSpeaker.Source.Live;
            Silence("Live is off.");
            if (playing) return;
            if (Headphones.Now == Headphones.Kind.None)
            {
                Say("Live needs headphones, or the amp hears itself and squeals. Plug them into the headset and press <b>Live</b> again. <b>Record</b> works without them.");
                return;
            }
            Want(AmpSpeaker.Source.Live);
        }

        void PressCheck() => Want(AmpSpeaker.Source.DelayCheck);

        /// <summary>Starts something that listens, once the player has allowed the microphone.</summary>
        void Want(AmpSpeaker.Source source)
        {
            Silence("Allow the microphone to use this.");
            _wanted = source;
            AmpInput.Ask();
            TryStart();
        }

        void TryStart()
        {
            switch (AmpInput.Permission)
            {
                case AmpInput.Permit.Asking: return;
                case AmpInput.Permit.Refused:
                    Silence("The app isn't allowed to use the microphone. You can allow it in the headset's settings, under app permissions.");
                    return;
            }
            AmpSpeaker.Source source = _wanted;
            _wanted = AmpSpeaker.Source.Off;
            if (source == AmpSpeaker.Source.Recording) _recorder = speaker.Record();
            else if (source == AmpSpeaker.Source.DelayCheck)
            {
                _check = speaker.CheckDelay();
                Say("Listening for clicks. Stay quiet for a few seconds. With headphones, hold one side against the front of the headset.");
            }
            else
            {
                speaker.PlayLive();
                SayLive();
            }
            Refresh();
        }

        void PlayPhrase()
        {
            _phrase ??= Phrase.Demo(speaker.SampleRate);
            speaker.Play(_phrase);
            Say(_ownPhrase ? "Your phrase is repeating. Turn the knobs to change its sound." : "A short riff is repeating. Turn the knobs, or press <b>Record</b> to use your own playing.");
            Refresh();
        }

        void SayLive()
        {
            string delay = PlayerPrefs.HasKey(DelayKey) ? $"about {PlayerPrefs.GetFloat(DelayKey):0} ms" : "a short delay. <b>Check delay</b> measures it";
            Say($"Live. You hear the amp with {delay}." +
                (Headphones.Now == Headphones.Kind.Wireless ? " Wireless headphones add more. A cable is quicker." : ""));
        }

        void Silence(string message)
        {
            speaker.Stop();
            _wanted = AmpSpeaker.Source.Off;
            _recorder = null;
            _check = null;
            Say(message);
            Refresh();
        }

        // ---- Every frame ----

        void Update()
        {
            if (Context == null) return;
            cabinet.Move(speaker.Now != AmpSpeaker.Source.Off, speaker.Loudness);
            if (_wanted != AmpSpeaker.Source.Off) TryStart();
            else if (speaker.InputBroken) Silence("The microphone stopped, which can happen when headphones are plugged in. Press the button again.");
            else if (_recorder != null) FollowRecording();
            else if (_check != null && _check.Done) FinishCheck();
            else if (speaker.Now == AmpSpeaker.Source.Live)
            {
                _lookAgain -= Time.unscaledDeltaTime;
                if (_lookAgain > 0) return;
                _lookAgain = 0.5f;
                if (Headphones.Now == Headphones.Kind.None) Silence("Live stopped because the headphones were unplugged.");
            }
        }

        void FollowRecording()
        {
            switch (_recorder.Now)
            {
                case PhraseRecorder.Step.GettingReady: Say("Get ready, and stay quiet for a moment."); break;
                case PhraseRecorder.Step.Waiting: Say("Play when you like. It starts at your first note."); break;
                case PhraseRecorder.Step.Playing: Say($"Recording {_recorder.Seconds:0} s. Stop playing for two seconds to finish."); break;
                case PhraseRecorder.Step.NothingHeard: Silence("No guitar heard. Move closer or play louder, and press <b>Record</b> again."); break;
                case PhraseRecorder.Step.Done:
                    _phrase = _recorder.Take();
                    _ownPhrase = true;
                    _recorder = null;
                    PlayPhrase();
                    break;
            }
        }

        async void FinishCheck()
        {
            DelayCheck check = _check;
            Silence("Working it out.");
            float? delay = await Task.Run(check.Milliseconds);
            // The mode may have been closed, or something else started, in the meantime.
            if (this == null || speaker.Now != AmpSpeaker.Source.Off || _wanted != AmpSpeaker.Source.Off) return;
            if (delay == null)
            {
                Say("The clicks weren't heard clearly. Turn up the headset's volume and try again in a quiet room.");
                return;
            }
            PlayerPrefs.SetFloat(DelayKey, delay.Value);
            Debug.Log($"GUITAR_AR_AMP delay {delay.Value:0.0} ms, headphones {Headphones.Now}");
            Say($"The delay is {delay.Value:0} ms. " + (delay.Value < 15 ? "That feels immediate."
                : delay.Value < 40 ? "Most players can get used to that."
                : "That sounds like an echo when you play live. <b>Record</b> avoids it."));
        }

        // ---- Settings ----

        void Apply()
        {
            speaker.Settings = _settings;
            cabinet.Show(_settings);
            for (int i = 0; i < knobs.Length; i++) knobs[i].Value = _settings[(Knob)i];
            for (int i = 0; i < speakers.Length; i++) speakers[i].image.color = i == (int)_settings.speaker ? On : Off;
            for (int i = 0; i < presets.Length; i++) presets[i].image.color = _settings.Equals(AmpSettings.Preset(i, _settings.volume)) ? On : Off;
            _saveNeeded = true;
        }

        void Load()
        {
            _settings = AmpSettings.Preset(0, 0.5f);
            string saved = PlayerPrefs.GetString(SettingsKey, "");
            if (saved.Length == 0) return;
            try { _settings = JsonUtility.FromJson<AmpSettings>(saved).Checked(); }
            catch (System.ArgumentException e) { Debug.LogWarning("The amp's saved settings can't be read: " + e.Message); }
        }

        void Save()
        {
            if (!_saveNeeded) return;
            PlayerPrefs.SetString(SettingsKey, JsonUtility.ToJson(_settings));
            _saveNeeded = false;
        }

        void Say(string message) => status.text = message;

        void Refresh()
        {
            AmpSpeaker.Source now = speaker.Now;
            record.image.color = now == AmpSpeaker.Source.Recording ? Busy : Off;
            record.GetComponentInChildren<TMP_Text>().text = now == AmpSpeaker.Source.Recording ? "Finish" : "Record";
            play.image.color = now == AmpSpeaker.Source.Phrase ? On : Off;
            play.GetComponentInChildren<TMP_Text>().text = now == AmpSpeaker.Source.Phrase ? "Stop" : "Play";
            live.image.color = now == AmpSpeaker.Source.Live ? On : Off;
            check.image.color = now == AmpSpeaker.Source.DelayCheck ? On : Off;
        }
    }
}
