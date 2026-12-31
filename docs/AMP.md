# Amp

An amp and speaker that stand in your room and change the sound of your own guitar. Choose **Amp** in the menu.

![The amp and its panel, in a preview made on a PC](images/amp.png)

## Using it

| Control | What it does |
|---|---|
| Gain, Bass, Middle, Treble, Reverb, Volume | Press a knob and slide up or right to turn it up, down or left to turn it down. The buttons below it take small steps. |
| Clean, Crunch, Lead, Acoustic | Ready-made sounds. They leave the volume alone. |
| Small, Big or No speaker | The speaker colours the sound as much as the amp does. No speaker keeps an acoustic guitar natural. |
| **Record** | Get ready and wait a second, then play. It starts at your first note and ends after two seconds of silence, or after 30 seconds. Your phrase then repeats through the amp while you turn the knobs. |
| **Play** | Repeats your phrase, or a short made-up riff if you haven't recorded one. |
| **Live** | You hear the amp while you play, a little late. Needs headphones. |
| **Check delay** | Measures how late. |

Take the amp by its handle, from near or by pointing, to put it anywhere. The sound comes from where it stands.
Your settings are kept. Recordings stay in memory only, and are gone when you close the amp.

## Why it isn't simply live

- **Delay.** Sound needs time to get from the microphone into the app, and out to the speaker. Others measured
  83 to 116 ms [for the microphone](https://github.com/samoylenkodmitry/Cranpose/pull/2456) and 36 ms
  [for the speaker](https://github.com/kevinraymond/fosfora/pull/184) on Quest 3, so about 140 ms together at
  best. Playing feels immediate below about 15 ms. The app can't remove a delay inside the headset.
- **Squealing.** The headset's speakers sit beside its microphones. A live amp would hear itself, louder each
  time round. So Live only starts with headphones, and stops when they are unplugged.

Repeating a phrase has neither problem, which is why it comes first.

## How it is built

| File in `Assets/GuitarAR/Modes/Amp/Runtime` | Purpose |
|---|---|
| `AmpSound` | The sound itself. Plain C#, tested without a headset. |
| `AmpSpeaker` | Runs `AmpSound` on Unity's audio thread, and places the result in the room. |
| `AmpInput` | Reads the microphone through Android's AAudio, and evens out its uneven delivery. Falls back to `GuitarMicrophone`. |
| `Phrase` | Records and repeats. |
| `DelayCheck` | Plays clicks and finds them in what the microphone hears. |

The amp opens its own microphone stream while it records, plays live or checks the delay, because
`GuitarMicrophone` delivers once per picture and so adds delay. Android lets one app do both at once.
Modes that listen will also hear the amp's speaker when headphones aren't used.

The project's audio buffer is 256 samples instead of 1024, to shorten the delay. This applies to all modes.

The prefab is generated: change `Editor/AmpBuilder.cs`, then **Guitar AR > Modes > Build Amp prefab**.
`AmpBuilder.BuildAndPreview` also writes pictures, and `Builds/Previews/amp-presets.wav` with the riff first
plain and then through each preset.
