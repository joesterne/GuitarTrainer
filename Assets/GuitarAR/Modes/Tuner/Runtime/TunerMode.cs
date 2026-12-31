using System;
using GuitarAR.Listening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GuitarAR.Modes.Tuner
{
    /// <summary>
    /// Hears the guitar and shows how far each string is from its note. It recognises the string by itself,
    /// so the hands can stay on the guitar. For a string that is far off, the player can choose it instead.
    /// </summary>
    public sealed class TunerMode : PracticeMode
    {
        [SerializeField] TMP_Text tuningName, stringName, note, offset, status;
        [SerializeField] Button previous, next, automatic;
        [SerializeField] RectTransform needle;
        [SerializeField] Image needleImage;
        [SerializeField, Tooltip("How far the needle can move from the middle, in canvas units.")] float needleTravel;
        [SerializeField, Tooltip("From the thickest string to the thinnest.")] TunerString[] strings;

        const string TuningKey = "Tuner.Tuning";
        const float LowestHertz = 45f;             // A new or very loose low string can be this low.
        const float FullScale = 50f, FarSemitones = 2.5f;
        const float NeedleSpeed = 14f, TextSeconds = 0.1f, SoundMissingAfter = 5f;
        static readonly Color Off = new Color(0.20f, 0.22f, 0.28f), On = new Color(0.16f, 0.50f, 0.38f);
        // Blue and orange stay apart for colour-blind players, and the words say the same.
        static readonly Color Low = new Color(0.45f, 0.72f, 1f), High = new Color(1f, 0.66f, 0.30f), Good = new Color(0.36f, 0.90f, 0.56f);
        static readonly Color Unknown = new Color(0.62f, 0.65f, 0.72f);

        GuitarListener _listener;
        IDisposable _sound;
        StringTuner _tuner;
        int _tuning;
        double _lastSound;
        float _needle, _textIn;

        internal StringTuner Tuner => _tuner;

        protected override void OnEnter()
        {
            Vector3 facing = Vector3.ProjectOnPlane(Context.Head.forward, Vector3.up);
            if (facing.sqrMagnitude < 0.04f) facing = Vector3.ProjectOnPlane(Context.Head.up, Vector3.up);
            transform.position = Context.Head.position + Quaternion.LookRotation(facing) * new Vector3(0f, -0.04f, 0.6f);
            transform.rotation = Quaternion.LookRotation(transform.position - Context.Head.position);

            _tuning = Mathf.Clamp(PlayerPrefs.GetInt(TuningKey, 0), 0, Tuning.All.Count - 1);
            _tuner = new StringTuner(Tuning.All[_tuning]);
            previous.onClick.AddListener(() => ChooseTuning(_tuning - 1));
            next.onClick.AddListener(() => ChooseTuning(_tuning + 1));
            automatic.onClick.AddListener(() => ChooseString(0));
            for (int i = 0; i < strings.Length; i++)
            {
                int number = strings.Length - i;
                // Pressing the chosen string again goes back to automatic.
                strings[i].Button.onClick.AddListener(() => ChooseString(_tuner.Only == number ? 0 : number));
            }

            _lastSound = GuitarListener.Now;
            _listener = new GuitarListener(Context.Microphone, LowestHertz);
            _listener.PitchRead += _tuner.Hear;
            _sound = Context.Microphone.Listen((samples, rate) => _lastSound = GuitarListener.Now);
            ShowTuning();
        }

        protected override void OnExit()
        {
            _listener?.Dispose();
            _sound?.Dispose();
        }

        void ChooseTuning(int index)
        {
            _tuning = (index + Tuning.All.Count) % Tuning.All.Count;
            PlayerPrefs.SetInt(TuningKey, _tuning);
            _tuner.Only = 0;
            _tuner.Tuning = Tuning.All[_tuning];
            ShowTuning();
        }

        void ChooseString(int number)
        {
            _tuner.Only = number;
            _textIn = 0f;
        }

        void ShowTuning()
        {
            tuningName.text = _tuner.Tuning.Name;
            for (int i = 0; i < strings.Length; i++) strings[i].SetNote(_tuner.Tuning.Letter(strings.Length - i));
            _textIn = 0f;
        }

        void Update()
        {
            if (_tuner == null) return;
            _tuner.Advance(GuitarListener.Now);

            StringTuner.Result now = _tuner.String > 0 ? _tuner[_tuner.String] : default;
            float target = Mathf.Clamp(now.Cents / FullScale, -1f, 1f) * needleTravel;
            _needle = Mathf.Lerp(_needle, target, 1f - Mathf.Exp(-NeedleSpeed * Time.unscaledDeltaTime));
            needle.anchoredPosition = new Vector2(_needle, 0f);

            // Numbers that change every frame can't be read.
            _textIn -= Time.unscaledDeltaTime;
            if (_textIn > 0f) return;
            _textIn = TextSeconds;
            Refresh(now);
        }

        /// <summary>Draws a result without a microphone, for pictures.</summary>
        internal void Preview(StringTuner tuner)
        {
            _tuner = tuner;
            ShowTuning();
            StringTuner.Result now = tuner[tuner.String];
            needle.anchoredPosition = new Vector2(Mathf.Clamp(now.Cents / FullScale, -1f, 1f) * needleTravel, 0f);
            _lastSound = GuitarListener.Now;
            Refresh(now);
        }

        void Refresh(StringTuner.Result now)
        {
            int number = _tuner.String;
            Color colour = ColourOf(now);
            if (!_tuner.Sounding) colour.a = 0.55f;
            needleImage.enabled = now.Heard;
            needleImage.color = offset.color = colour;
            stringName.text = number > 0 ? $"String {number}" : "";
            note.text = number > 0 ? _tuner.Tuning.Letter(number) : "";
            offset.text = Offset(now) + (now.Heard && !now.InTune && Mathf.Abs(now.Cents) < 100f ? "<size=60%> cents</size>" : "");
            for (int i = 0; i < strings.Length; i++) strings[i].Show(_tuner[strings.Length - i], strings.Length - i == number);
            automatic.image.color = _tuner.Only == 0 ? On : Off;
            status.text = GuitarListener.Now - _lastSound > SoundMissingAfter
                ? "No sound from the microphone. Allow it for this app, and check that it isn't muted."
                : Advice(now);
        }

        string Advice(StringTuner.Result now)
        {
            int number = _tuner.String;
            if (_tuner.AllInTune && !_tuner.Sounding) return "All six are in tune. Check each once more, because tuning one string can shift the others.";
            if (!now.Heard) return number > 0 ? $"Pluck string {number} and let it ring." : "Pluck one string and let it ring. Keep the others quiet.";
            if (now.InTune) return "In tune.";
            float semitones = Mathf.Abs(now.Cents) / 100f;
            if (Mathf.Abs(now.Cents) <= StringTuner.InTuneCents) return "Nearly there. Let it ring.";
            string way = now.Cents < 0f ? "low" : "high";
            // Winding the wrong string up can break it, so ask first.
            if (semitones >= FarSemitones) return $"About {semitones:0} semitones too {way}. Is this string {number}?";
            string turn = now.Cents < 0f ? "Tighten" : "Loosen";
            return semitones < 0.15f ? $"A little too {way}. {turn} it slightly." : $"Too {way}. {turn} the string.";
        }

        internal static Color ColourOf(StringTuner.Result result) =>
            !result.Heard ? Unknown : result.InTune || Mathf.Abs(result.Cents) <= StringTuner.InTuneCents ? Good : result.Cents < 0f ? Low : High;

        internal static string Offset(StringTuner.Result result) =>
            !result.Heard ? "-"
            : result.InTune ? "In tune"
            : Mathf.Abs(result.Cents) >= 100f ? $"{result.Cents / 100f:+0.0;-0.0} st"
            : $"{result.Cents:+0;-0;0}";
    }
}
