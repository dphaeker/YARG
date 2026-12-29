using System;
using System.Collections.Generic;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD.DrumSheet
{
    /// <summary>
    /// Turns a drum chart into measures, beat groups and note values that can be drawn as sheet music.
    /// </summary>
    public class DrumSheetLayout
    {
        public class Onset
        {
            public uint Tick;

            /// <summary>The first note of the whole chord, including the notes that are in the other voice.</summary>
            public DrumSheetNote Note;

            /// <summary>The notes that share this onset's stem.</summary>
            public readonly List<DrumSheetNote> Notes = new();

            /// <summary>Number of flags/beams: 0 = quarter or longer, 1 = eighth, 2 = sixteenth...</summary>
            public int Flags;
            public bool Dotted;
        }

        /// <summary>
        /// The notes of one beat that share stems and beams. The cymbals and the drums each have their own,
        /// so that a kick or snare between two hi-hats doesn't change how long the hi-hats look.
        /// </summary>
        public class Voice
        {
            public bool IsTriplet;

            public readonly List<Onset> Onsets = new();

            /// <summary>The rest at the start of the beat. Only drawn if <see cref="HasRest"/> is set.</summary>
            public bool HasRest;
            public int  RestFlags;
            public bool RestDotted;
        }

        /// <summary>One beat's worth of notes.</summary>
        public class Group
        {
            public uint Start;
            public uint End;

            /// <summary>The first note of every chord in this beat.</summary>
            public readonly List<DrumSheetNote> Chords = new();

            /// <summary>The cymbals, with their stems up.</summary>
            public readonly Voice Upper = new();

            /// <summary>The drums and the hi-hat pedal, with their stems down.</summary>
            public readonly Voice Lower = new();

            /// <summary>The rest at the start of the beat, if neither voice has a note there.</summary>
            public bool HasRest;
            public int  RestFlags;
            public bool RestDotted;
        }

        public class Measure
        {
            public uint Start;
            public uint End;
            public uint Numerator;
            public uint Denominator;
            public bool ShowTimeSignature;
            public string Section;

            public bool IsEmpty = true;
            public readonly List<Group> Groups = new();

            /// <summary>Where the last note is, or <see cref="Start"/> if there are none.</summary>
            public uint LastNoteTick;

            /// <summary>
            /// Finds where the cursor should be. It lines up with every note, and only starts moving across
            /// the empty space around the bar line after the last one.
            /// </summary>
            /// <param name="firstBeatX">The position of this measure's first beat.</param>
            /// <param name="barLineX">The position of the bar line at the end of this measure.</param>
            /// <param name="nextBeatX">The position of the next measure's first beat.</param>
            public float GetCursorX(double tick, float firstBeatX, float barLineX, float nextBeatX)
            {
                double length = End - Start;
                double lastNoteX = firstBeatX + (barLineX - firstBeatX) * ((LastNoteTick - Start) / length);
                if (tick <= LastNoteTick)
                {
                    double progress = Math.Max(0, (tick - Start) / length);
                    return (float) (firstBeatX + (barLineX - firstBeatX) * progress);
                }

                double remaining = Math.Min(1, (tick - LastNoteTick) / (End - LastNoteTick));
                return (float) (lastNoteX + (nextBeatX - lastNoteX) * remaining);
            }
        }

        // Note lengths, in quarter notes
        private static readonly (double Length, int Flags, bool Dotted)[] StraightValues =
        {
            (1.5, 0, true), (1.0, 0, false), (0.75, 1, true), (0.5, 1, false), (0.375, 2, true),
            (0.25, 2, false), (0.1875, 3, true), (0.125, 3, false), (0.0625, 4, false)
        };

        private static readonly (double Length, int Flags, bool Dotted)[] TripletValues =
        {
            (1.0, 0, false), (2.0 / 3, 0, false), (0.5, 1, true), (1.0 / 3, 1, false), (1.0 / 6, 2, false),
            (1.0 / 12, 3, false), (1.0 / 24, 4, false)
        };

        private readonly uint _resolution;

        // The cymbals in the chart, by tick and the pad they have without pro drums
        private readonly Dictionary<(uint Tick, int Pad), int> _cymbals = new();

        // The sheet note made for each of the engine's notes
        private readonly Dictionary<DrumNote, DrumSheetNote> _sheetNotes = new();

        public List<Measure> Measures { get; } = new();

        public DrumSheetLayout(SongChart chart)
        {
            var sync = chart.SyncTrack;
            _resolution = sync.Resolution;

            uint lastTick = sync.Beatlines.Count > 0 ? sync.Beatlines[^1].Tick : 0;
            BuildMeasures(sync, Math.Max(lastTick, chart.GetLastTick()));

            foreach (var section in chart.Sections)
            {
                var measure = Measures[FindMeasure(section.Tick)];
                measure.Section ??= GetSectionName(section.Name);
            }
        }

        /// <summary>
        /// Without pro drums, cymbals are the same as toms. This makes them show up as cymbals anyway.
        /// </summary>
        public void AddProNotes(List<DrumNote> proNotes)
        {
            foreach (var chord in proNotes)
            {
                foreach (var note in chord.AllNotes)
                {
                    int tom = GetTom(note.Pad);
                    if (tom != note.Pad)
                    {
                        _cymbals[(note.Tick, tom)] = note.Pad;
                    }
                }
            }
        }

        /// <returns>The pad that the note should be shown as.</returns>
        public int GetDisplayPad(DrumNote note)
        {
            return _cymbals.TryGetValue((note.Tick, note.Pad), out int cymbal) ? cymbal : note.Pad;
        }

        /// <summary>
        /// Makes sheet notes for the engine's notes. Hits on them are reported by the engine.
        /// </summary>
        public List<DrumSheetNote> CreateSheetNotes(List<DrumNote> notes)
        {
            var sheetNotes = new List<DrumSheetNote>(notes.Count);
            foreach (var chord in notes)
            {
                DrumSheetNote parent = null;
                foreach (var note in chord.AllNotes)
                {
                    if (!_sheetNotes.TryGetValue(note, out var sheetNote))
                    {
                        sheetNote = new DrumSheetNote
                        {
                            Tick = note.Tick,
                            Time = note.Time,
                            Pad = GetDisplayPad(note),
                            IsGhost = note.IsGhost,
                            IsAccent = note.IsAccent,
                            Source = note
                        };
                        _sheetNotes.Add(note, sheetNote);
                        if (parent == null)
                        {
                            parent = sheetNote;
                        }
                        else
                        {
                            parent.AddChildNote(sheetNote);
                        }
                    }
                    else
                    {
                        parent ??= sheetNote.ParentOrSelf;
                    }
                }

                if (parent != null)
                {
                    sheetNotes.Add(parent);
                }
            }

            return sheetNotes;
        }

        /// <returns>The sheet note made for one of the engine's notes, or <c>null</c>.</returns>
        public DrumSheetNote GetSheetNote(DrumNote note)
        {
            return note != null && _sheetNotes.TryGetValue(note, out var sheetNote) ? sheetNote : null;
        }

        /// <summary>
        /// Makes sheet notes for the full drum part. The engine doesn't play these, so the sheet checks
        /// the hits on them itself.
        /// </summary>
        public static List<DrumSheetNote> CreateEliteSheetNotes(List<EliteDrumNote> notes)
        {
            var sheetNotes = new List<DrumSheetNote>(notes.Count);
            foreach (var chord in notes)
            {
                DrumSheetNote parent = null;
                foreach (var note in chord.AllNotes)
                {
                    // Invisible hi-hat pedal notes only close the hi-hat, and aren't played
                    if (note.Pad == (int) EliteDrumNote.EliteDrumPad.HatPedal && note.IsInvisibleTerminator)
                    {
                        continue;
                    }

                    var sheetNote = new DrumSheetNote
                    {
                        Tick = note.Tick,
                        Time = note.Time,
                        Pad = note.Pad,
                        IsGhost = note.IsGhost,
                        IsAccent = note.IsAccent,
                        IsOpenHiHat = note.Pad == (int) EliteDrumNote.EliteDrumPad.HiHat && note.IsOpen
                    };

                    if (parent == null)
                    {
                        parent = sheetNote;
                    }
                    else
                    {
                        parent.AddChildNote(sheetNote);
                    }
                }

                if (parent != null)
                {
                    sheetNotes.Add(parent);
                }
            }

            return sheetNotes;
        }

        private static int GetTom(int pad)
        {
            return (FourLaneDrumPad) pad switch
            {
                FourLaneDrumPad.YellowCymbal => (int) FourLaneDrumPad.YellowDrum,
                FourLaneDrumPad.BlueCymbal   => (int) FourLaneDrumPad.BlueDrum,
                FourLaneDrumPad.GreenCymbal  => (int) FourLaneDrumPad.GreenDrum,
                _                            => pad
            };
        }

        private static string GetSectionName(string name)
        {
            name = name.Replace('_', ' ').Trim();

            // Charts without sections get percentages instead (like "30% - 40%"), which don't belong on a score
            if (name.Length == 0 || name.EndsWith("%"))
            {
                return null;
            }

            return char.ToUpperInvariant(name[0]) + name[1..];
        }

        private void BuildMeasures(SyncTrack sync, uint lastTick)
        {
            var signatures = sync.TimeSignatures;
            for (int i = 0; i < signatures.Count; i++)
            {
                var signature = signatures[i];
                uint end = i + 1 < signatures.Count ? signatures[i + 1].Tick : lastTick + 1;
                uint length = Math.Max(1, _resolution * 4 * signature.Numerator / signature.Denominator);

                bool first = i == 0 || signature.Numerator != signatures[i - 1].Numerator ||
                    signature.Denominator != signatures[i - 1].Denominator;

                for (uint start = signature.Tick; start < end; start += length)
                {
                    uint measureEnd = start + length;
                    if (i + 1 < signatures.Count)
                    {
                        // A misplaced time signature can cut the previous measure short
                        measureEnd = Math.Min(measureEnd, end);
                    }

                    Measures.Add(new Measure
                    {
                        Start = start,
                        End = measureEnd,
                        Numerator = signature.Numerator,
                        Denominator = signature.Denominator,
                        ShowTimeSignature = first
                    });
                    first = false;
                }
            }
        }

        public int FindMeasure(uint tick)
        {
            int low = 0;
            int high = Measures.Count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (Measures[middle].Start <= tick)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return low;
        }

        public void SetNotes(List<DrumSheetNote> notes, DrumSheetNotation notation)
        {
            int noteIndex = 0;
            foreach (var measure in Measures)
            {
                measure.Groups.Clear();
                measure.IsEmpty = true;
                measure.LastNoteTick = measure.Start;

                uint groupLength = GetGroupLength(measure);
                for (uint start = measure.Start; start < measure.End; start += groupLength)
                {
                    var group = new Group
                    {
                        Start = start,
                        End = Math.Min(start + groupLength, measure.End)
                    };

                    while (noteIndex < notes.Count && notes[noteIndex].Tick < group.End)
                    {
                        var note = notes[noteIndex++];
                        if (note.Tick >= group.Start)
                        {
                            group.Chords.Add(note);
                            AddToVoices(group, note, notation);
                        }
                    }

                    FinishGroup(group);
                    measure.Groups.Add(group);
                    if (group.Chords.Count > 0)
                    {
                        measure.IsEmpty = false;
                        measure.LastNoteTick = group.Chords[^1].Tick;
                    }
                }
            }
        }

        private uint GetGroupLength(Measure measure)
        {
            // 6/8, 9/8, 12/8... are felt in dotted quarters, everything else in quarters
            bool isCompound = measure.Denominator == 8 && measure.Numerator % 3 == 0;
            return isCompound ? _resolution * 3 / 2 : _resolution;
        }

        private static void AddToVoices(Group group, DrumSheetNote chord, DrumSheetNotation notation)
        {
            Onset upper = null;
            Onset lower = null;
            foreach (var note in chord.AllNotes)
            {
                if (DrumSheetStaff.IsUpperVoice(notation, note.Pad))
                {
                    upper ??= new Onset { Tick = chord.Tick, Note = chord };
                    upper.Notes.Add(note);
                }
                else
                {
                    lower ??= new Onset { Tick = chord.Tick, Note = chord };
                    lower.Notes.Add(note);
                }
            }

            if (upper != null)
            {
                group.Upper.Onsets.Add(upper);
            }

            if (lower != null)
            {
                group.Lower.Onsets.Add(lower);
            }
        }

        private void FinishGroup(Group group)
        {
            FinishVoice(group, group.Upper);
            FinishVoice(group, group.Lower);

            uint firstTick = group.Chords.Count > 0 ? group.Chords[0].Tick : group.End;
            bool isTriplet = group.Upper.IsTriplet || group.Lower.IsTriplet;
            group.HasRest = TryGetRest(group.Start, firstTick, isTriplet, out group.RestFlags, out group.RestDotted);
            if (group.HasRest)
            {
                // One rest is enough when both voices are silent
                group.Upper.HasRest = false;
                group.Lower.HasRest = false;
            }
        }

        private void FinishVoice(Group group, Voice voice)
        {
            // A voice without any notes in this beat is left out completely
            if (voice.Onsets.Count == 0)
            {
                return;
            }

            foreach (var onset in voice.Onsets)
            {
                double position = (onset.Tick - group.Start) / (double) _resolution;
                if (!IsOnGrid(position, 16) && IsOnGrid(position, 24))
                {
                    voice.IsTriplet = true;
                    break;
                }
            }

            voice.HasRest = TryGetRest(group.Start, voice.Onsets[0].Tick, voice.IsTriplet, out voice.RestFlags,
                out voice.RestDotted);

            for (int i = 0; i < voice.Onsets.Count; i++)
            {
                var onset = voice.Onsets[i];
                uint end = i + 1 < voice.Onsets.Count ? voice.Onsets[i + 1].Tick : group.End;
                double length = (end - onset.Tick) / (double) _resolution;
                (onset.Flags, onset.Dotted) = GetValue(length, voice.IsTriplet);
            }
        }

        private bool TryGetRest(uint start, uint firstTick, bool isTriplet, out int flags, out bool dotted)
        {
            double length = (firstTick - start) / (double) _resolution;
            (flags, dotted) = (0, false);

            // Ignore notes that are just slightly late
            if (length <= 0.06)
            {
                return false;
            }

            (flags, dotted) = GetValue(length, isTriplet);
            return true;
        }

        private static bool IsOnGrid(double position, int divisions)
        {
            double scaled = position * divisions;
            return Math.Abs(scaled - Math.Round(scaled)) < 0.05;
        }

        private static (int Flags, bool Dotted) GetValue(double length, bool isTriplet)
        {
            var values = isTriplet ? TripletValues : StraightValues;
            var best = values[0];
            double bestError = double.MaxValue;
            foreach (var value in values)
            {
                double error = Math.Abs(Math.Log(length / value.Length));
                if (error < bestError)
                {
                    best = value;
                    bestError = error;
                }
            }

            return (best.Flags, best.Dotted);
        }
    }
}
