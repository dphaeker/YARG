# What's different in this version of YARG

This is dphaeker's personal, unofficial version of [YARG](https://github.com/YARC-Official/YARG). It's made for playing along to songs on real instruments: an electronic drum kit, an electric guitar, a bass and a microphone, together on one screen. It's built and tested on a Mac.

It stands on the work of two other projects:

- **[YARG](https://github.com/YARC-Official/YARG)** by YARC and its contributors is the game itself.
- **[YARG Real Guitar](https://github.com/extralifemike/YARG)** by [extralifemike](https://github.com/extralifemike) is what makes a real guitar or bass playable. Its version 0.4.0 is merged in here.

The note recognition and the scoring are in a separate part, [YARG.Core](https://github.com/dphaeker/YARG.Core/tree/drum-latest), which is forked from [YARC's](https://github.com/YARC-Official/YARG.Core) with [extralifemike's](https://github.com/extralifemike/YARG.Core) changes merged in too.

Please don't report problems with this version to either of them, unless the same thing happens in their own version.

## Added by YARG Real Guitar (extralifemike)

The Real Guitar instrument for lead, rhythm and bass, the highway with strings and frets, the note recognition that listens to your guitar, the tuner, and the Guitar Pro Linker that makes charts from tabs. [REAL-GUITAR.md](REAL-GUITAR.md) is that project's own guide, and explains all of it.

## Added in this version

### Real guitar and bass
- Works on a Mac, with an audio interface such as a Focusrite Scarlett. The original is for Windows.
- The audio input is picked in the player's profile, so each player can have their own.
- Players without a controller can pick lead guitar, rhythm guitar, bass or vocals from one list while getting a song ready.
- Better recognition of low bass strings, and of single notes picked while other strings are still ringing.
- A pick counts for the nearest note.

### Drums
- A sheet music view, with a moving cursor and circles that show how early or late each hit was.
- The sheet can be on screen next to the other players' highways, and is chosen on the drummer's card.
- With an Elite Drums profile, the sheet shows the full drum part and checks which drum was really played.
- Roland kits work without setting up each pad, and any zone of a tom, crash or hi-hat counts as that drum.
- When binding a kit, you can click a drum and then hit its pad, in any order.
- Pads no longer change the speed or restart the section in practice mode.
- Practice charts can hide the notes for a few bars, so the drummer keeps time alone (`[play_alone]` and `[play_together]` in the EVENTS track). `[own_click]` turns off the built-in metronome for that chart.

### Tab and sheet music
- Guitar and bass can be shown as tab or as sheet music instead of a highway, with bends, slides, hammer-ons, pull-offs, palm mutes and harmonics.
- Vocals can be shown as sheet music with the lyrics, and a dot at the pitch you're singing.
- Up to four players can have a page at the same time, and anyone else keeps their highway next to it.
- Each player picks this on their own card while getting a song ready, or in the settings.

### Tempo and speed
- The BPM is shown while getting a song ready, while playing (under the time), and in practice mode. It follows the song speed.
- The song can be slowed down or sped up in the middle of a song, with Slower and Faster in the pause menu. The pitch stays the same. After such a change, the score and the replay aren't saved.

### Microphone and sound
- Each player can keep or remove the original recording of their own instrument, on their card or in the settings.
- The recorded drums keep playing when the drummer misses or stops.
- The vocal mic no longer falls behind when a guitar input is opened.
- Lower sound delay on a Mac.

### Profiles
- The edit side of the profiles screen shows right away, also for profiles that aren't connected.
- Joining with the mouse no longer turns a guitar profile into vocals.

## Credits

- **YARG**: YARC and the [YARG contributors](https://github.com/YARC-Official/YARG/graphs/contributors)
- **YARG Real Guitar**: [extralifemike](https://github.com/extralifemike)
- **Changes in this version**: [dphaeker](https://github.com/dphaeker), written with the help of Claude

## License

Like YARG and YARG Real Guitar, this version is under the [GNU Lesser General Public License v3.0](LICENSE) or later. The external licenses listed in the [YARG readme](README.md#-external-licenses) apply here too.
