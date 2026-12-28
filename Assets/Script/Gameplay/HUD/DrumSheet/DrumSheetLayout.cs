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
            public DrumSheetNote Note;

            /// <summary>Number of flags/beams: 0 = quarter or longer, 1 = eighth, 2 = sixteenth...</summary>
            public int Flags;
            public bool Dotted;
        }

        /// <summary>One beat's worth of notes, which are beamed together.</summary>
        public class Group
        {
            public uint Start;
            public uint End;
            public bool IsTriplet;

            public readonly List<Onset> Onsets = new();

            /// <summary>The rest at the start of the group. Only drawn if <see cref="HasRest"/> is set.</summary>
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

        public void SetNotes(List<DrumSheetNote> notes)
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
                            group.Onsets.Add(new Onset { Tick = note.Tick, Note = note });
                        }
                    }

                    FinishGroup(group);
                    measure.Groups.Add(group);
                    if (group.Onsets.Count > 0)
                    {
                        measure.IsEmpty = false;
                        measure.LastNoteTick = group.Onsets[^1].Tick;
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

        private void FinishGroup(Group group)
        {
            foreach (var onset in group.Onsets)
            {
                double position = (onset.Tick - group.Start) / (double) _resolution;
                if (!IsOnGrid(position, 16) && IsOnGrid(position, 24))
                {
                    group.IsTriplet = true;
                    break;
                }
            }

            uint firstTick = group.Onsets.Count > 0 ? group.Onsets[0].Tick : group.End;
            if (firstTick > group.Start)
            {
                double length = (firstTick - group.Start) / (double) _resolution;

                // Ignore notes that are just slightly late
                if (length > 0.06)
                {
                    group.HasRest = true;
                    (group.RestFlags, group.RestDotted) = GetValue(length, group.IsTriplet);
                }
            }

            for (int i = 0; i < group.Onsets.Count; i++)
            {
                var onset = group.Onsets[i];
                uint end = i + 1 < group.Onsets.Count ? group.Onsets[i + 1].Tick : group.End;
                double length = (end - onset.Tick) / (double) _resolution;
                (onset.Flags, onset.Dotted) = GetValue(length, group.IsTriplet);
            }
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
