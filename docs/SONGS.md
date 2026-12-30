# Songs

The app reads your own files, and ships with ten classics and ten exercises.

## Add your own files

It reads MusicXML (`.musicxml`, `.mxl`, `.xml`), MIDI (`.mid`, `.midi`) and Guitar Pro 3 to 8
(`.gp3`, `.gp4`, `.gp5`, `.gpx`, `.gp`).

1. Install the app, open **Songs**, and press **My files** once. This creates the folder.
2. Connect the headset to the PC and copy a file:

```powershell
metavr files push "C:\Music\My song.gp5" "/sdcard/Android/data/com.joesterne.guitararpractice/files/Songs/My song.gp5"
```

3. Press **My files** again. Files in subfolders are listed too.

Uninstalling the app deletes this folder, so keep your originals. In the Unity editor, the folder is
`Songs` inside `Application.persistentDataPath`, and the app shows the full path when it is empty.

**Not tested on a headset yet.** See [HEADSET_TEST.md](HEADSET_TEST.md#songs).

## What is kept

Every part of a file is kept, not only the guitar, with lyrics, chords, repeats and tempo changes. If a
file has no string and fret numbers, the app chooses them and says so.

- MIDI files have no written notation, only when each note sounds.
- Swing is marked but not applied to the times.
- The Guitar Pro readers were tested with files built by the tests from the known layouts, not with
  files saved by Guitar Pro.

## Where the bundled music comes from

Only the melodies are old. Every arrangement (keys, chords, bass, fingering) was made for this project,
and no edition or recording was copied.

| Song | Source of the melody | Why it is free to use |
|---|---|---|
| Twinkle, Twinkle, Little Star | French melody "Ah! vous dirai-je, maman", 1761 | Published before 1931, author unknown |
| Ode to Joy | Ludwig van Beethoven, Symphony No. 9, 1824 | Beethoven died in 1827 |
| Jingle Bells (chorus) | After James Lord Pierpont, 1857. The chorus known today differs from his and was recorded by 1898 | Pierpont died in 1893. The later chorus has no known author |
| Aura Lea (verse) | George R. Poulton, 1861 | Poulton died in 1867 |
| Amazing Grace | Tune "New Britain", 1829, in the form E. O. Excell published by 1910 | Excell died in 1921 |
| Silent Night | Franz Xaver Gruber, 1818, in the form sung today | Gruber died in 1863 |
| Auld Lang Syne | Scottish melody, printed with the words in 1799 | Published before 1931, author unknown |
| Greensleeves | English melody, registered in 1580 | Published before 1931, author unknown |
| Minuet in G (first part) | Christian Petzold, in the 1725 notebook for Anna Magdalena Bach | Petzold died in 1733 |
| Für Elise (theme) | Ludwig van Beethoven, 1810, published 1867 | Beethoven died in 1827 |

The exercises were written for this project.

## For other features

`GuitarAR.Songs` holds the shared song data. Reference the assembly of that name.

```csharp
SongLibrary.CurrentChanged += Show;          // Remove this again in OnExit.
Song song = SongLibrary.Current;             // Null until the player has chosen one.
Part guitar = song.GuitarPart;               // Every other part is in song.Parts.
foreach (Note note in guitar.Notes) { }      // As written, for drawing.
foreach (PlayedNote n in new PlayedSong(song).Notes(guitar)) { } // In seconds, with repeats, for playing.
```

- `Note.Pitch` is what sounds. Guitar music is written an octave higher: see `Part.WrittenTranspose`.
- String 1 is the thinnest, and frets count from the capo.
- Treat a song as read-only, because every feature shares the same one.
