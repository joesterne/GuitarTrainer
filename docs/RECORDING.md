# Recording

Records your guitar's sound together with both hands, and plays it back with the giant hands repeating
exactly what you did. Choose **Recording** in the menu.

![A take being replayed, in a preview made on a PC](images/recording.png)

## Using it

| Control | What it does |
|---|---|
| **Record** | Three ticks, then play. It ends by itself after six seconds of silence, or press **Finish**. A take can be up to ten minutes. |
| **Play**, **Pause** | Replays the take. While paused, the giant hands hold their pose so you can study it. |
| **Stop** | Gives the giant hands back to you. This also happens at the end of the take. |
| **Back 5 s**, **Skip 5 s** | Jump within the take. |
| **Hands earlier**, **Hands later** | Moves the hands against the sound if they don't match, 20 ms at a time. New takes use the same setting. |
| **Delete** | Press twice. There is no way back. |

- The waiting before your first note and the reach for the button at the end are cut off.
- Closing the mode or taking off the headset while recording saves what you played so far.
- Takes stay on the headset. Nothing is uploaded. A minute takes about 9 MB.
- You can sit somewhere else when you replay. The hands appear where the giant hands stand now.
- The giant hands can show either the take or you, not both.

## Copying a take to a computer

Each take is a folder. `sound.wav` opens in any audio program. The recording holds everything the microphone
heard, so don't add takes to this public repository.

```powershell
metavr files ls "/sdcard/Android/data/com.joesterne.guitararpractice/files/Takes"
metavr files pull "/sdcard/Android/data/com.joesterne.guitararpractice/files/Takes/DATE_TIME/sound.wav"
```

## Headset test

Only tested on a PC with made-up hands and sound. What a headset has to show:

| Check | If it fails |
|---|---|
| The panel, to the right, can be read and pressed with the guitar on your lap, and playing never presses it | Note which hand or arm pressed it |
| The three ticks can be heard, and your first note is not cut off | Note how much is missing |
| The replayed guitar sounds like a guitar, and long notes ring out | The headset's noise suppression is fading them. Compare with the **Listening check** |
| It ends by itself after six seconds of silence, and not in the middle of quiet playing | Note how loud the room was |
| Strum hard a few times and replay it: giant hand and sound match | Use **Hands earlier** or **Hands later**, and write down the final number |
| The app stays smooth during a five minute take, and saving it takes a few seconds at most | Note when it stuttered |
| Take the headset off while recording, and put it on again: the take is in the list | |
| With `metavr device fov-sim enable`, the text above the giant hands fits in view | |

## Using takes in other modes

Reference `GuitarAR.Takes`. It knows nothing about the Recording mode, so jam layers or lessons can use it.

```csharp
List<TakeInfo> takes = TakeLibrary.List();            // Newest first.
Take take = TakeLibrary.Load(takes[0]);               // Reads a few MB, so do it on another thread.

player.Open(take);                                    // A TakePlayer on an object with an AudioSource.
player.Play();                                        // Several can play side by side, one for each layer.

// Hands beside the player's own. Pass the filled frame to GiantHand.Show.
take.ReadHand(Side.Left, player.Position, stage.PlaySpace, frame);

// Or let the take stand in for the player's hands everywhere. Put the old source back afterwards.
Context.Hands.Source = new TakeHands(player, () => stage.PlaySpace);
```

| Type | Purpose |
|---|---|
| `TakeRecorder` | Collects sound and hands on one clock, counts in, notices the end, and trims. |
| `Take` | Plain mono samples, the hands, and the details in `TakeInfo`. |
| `HandTrack` | Both hands over time: every joint, whether it was tracked, and the headset's confidence per finger. |
| `TakeLibrary` | One folder per take: `take.json`, `sound.wav`, `hands.bin`. |
| `TakePlayer` | Plays the sound and says where in the take it is. |

Takes keep the raw hands. Replaying steadies them the same way as live ones, so later improvements to the
steadying also improve old takes.

`TakePlayer` instances don't start on exactly the same sample. Jam layers that must stay in time need a shared start.

The Amp mode's **Record** is something else: a short phrase that repeats while you turn knobs, and is never saved.

The prefab is generated: change `Editor/RecordingBuilder.cs`, then **Guitar AR > Modes > Build Recording prefab**.
