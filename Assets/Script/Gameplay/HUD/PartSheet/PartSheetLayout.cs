using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core.Chart;
using YARG.Gameplay.HUD.Sheet;

namespace YARG.Gameplay.HUD.PartSheet
{
    /// <summary>
    /// Turns a guitar, bass or vocal part into measures, beat groups and note values that can be drawn.
    /// </summary>
    public class PartSheetLayout : SheetLayout<PartSheetLayout.Measure>
    {
        public class Measure : SheetMeasure
        {
            public readonly List<PartSheetGroup> Groups = new();
        }

        // The steps (C, D, E...) in an octave that the twelve pitches are on, without accidentals
        private static readonly int[] NaturalSteps = { 0, -1, 1, -1, 2, 3, -1, 4, -1, 5, -1, 6 };
        private static readonly int[] StepPitches = { 0, 2, 4, 5, 7, 9, 11 };

        // The order that sharps are added to a key signature. Flats go the other way.
        private static readonly int[] SharpOrder = { 3, 0, 4, 1, 5, 2, 6 };

        // Notes further from the staff than this aren't given more room
        private const int LOWEST_ROOM  = -10;
        private const int HIGHEST_ROOM = 19;

        // Shorter notes than sixteenths are hardly ever meant that way in a sung or transcribed part
        private const int MAX_FLAGS = 3;

        /// <summary>Every note of the part, in order.</summary>
        public List<PartSheetEvent> Events { get; private set; } = new();

        public PartSheetClef Clef { get; private set; }

        /// <summary>How many sharps the key has, or how many flats if it's negative.</summary>
        public int Key { get; private set; }

        /// <summary>The lowest and highest place on the staff that needs room.</summary>
        public int LowestStep { get; private set; }
        public int HighestStep { get; private set; } = 8;

        public PartSheetLayout(SongChart chart) : base(chart)
        {
        }

        public void SetEvents(List<PartSheetEvent> events, PartSheetClef clef, int key)
        {
            Events = events;
            Clef = clef;
            Key = key;
            LowestStep = 0;
            HighestStep = 8;

            int index = 0;
            uint heldUntil = 0;
            foreach (var measure in Measures)
            {
                measure.Groups.Clear();
                measure.IsEmpty = true;
                measure.LastNoteTick = measure.Start;

                uint groupLength = GetGroupLength(measure);
                for (uint start = measure.Start; start < measure.End; start += groupLength)
                {
                    var group = new PartSheetGroup
                    {
                        Start = start,
                        End = Math.Min(start + groupLength, measure.End)
                    };

                    while (index < events.Count && events[index].Tick < group.End)
                    {
                        var sheetEvent = events[index++];
                        if (sheetEvent.Tick >= group.Start)
                        {
                            group.Events.Add(sheetEvent);
                        }
                    }

                    uint next = index < events.Count ? events[index].Tick : uint.MaxValue;
                    FinishGroup(measure, group, next, ref heldUntil);
                    measure.Groups.Add(group);
                    if (group.Events.Count > 0)
                    {
                        measure.LastNoteTick = group.Events[^1].Tick;
                    }
                }

                // A note held over from the measure before isn't a rest
                measure.IsEmpty = measure.Groups.All(group => group.Events.Count == 0 && group.HasRest);
                PlaceOnStaff(measure);
            }

            LowestStep = Math.Max(LOWEST_ROOM, LowestStep);
            HighestStep = Math.Min(HIGHEST_ROOM, HighestStep);
        }

        private void FinishGroup(Measure measure, PartSheetGroup group, uint next, ref uint heldUntil)
        {
            foreach (var sheetEvent in group.Events)
            {
                double position = (sheetEvent.Tick - group.Start) / (double) _resolution;
                if (!IsOnGrid(position, 16) && IsOnGrid(position, 24))
                {
                    group.IsTriplet = true;
                    break;
                }
            }

            uint firstTick = group.Events.Count > 0 ? group.Events[0].Tick : group.End;
            group.HasRest = TryGetRest(group.Start, firstTick, group.IsTriplet, out group.RestFlags, out group.RestDotted);
            if (heldUntil > group.Start + (firstTick - group.Start) / 2)
            {
                // The note before is still sounding
                group.HasRest = false;
            }

            for (int i = 0; i < group.Events.Count; i++)
            {
                var sheetEvent = group.Events[i];
                uint following = i + 1 < group.Events.Count ? group.Events[i + 1].Tick : next;
                uint end = Math.Min(following, group.End);
                double length = Math.Max(1, end - sheetEvent.Tick) / (double) _resolution;
                (sheetEvent.Flags, sheetEvent.Dotted) = GetValue(length, group.IsTriplet);
                sheetEvent.Flags = Math.Min(sheetEvent.Flags, MAX_FLAGS);
                sheetEvent.LongLength = 0;
                sheetEvent.WrittenEnd = end;

                uint soundEnd = Math.Min(Math.Min(sheetEvent.TickEnd, following), measure.End);
                double held = soundEnd > sheetEvent.Tick ? (soundEnd - sheetEvent.Tick) / (double) _resolution : 0;
                if (held >= 1.75)
                {
                    sheetEvent.LongLength = held >= 3.75 ? 4 : held >= 2.75 ? 3 : 2;
                    sheetEvent.Flags = 0;
                    sheetEvent.Dotted = sheetEvent.LongLength == 3;
                    sheetEvent.WrittenEnd = sheetEvent.Tick + (uint) (sheetEvent.LongLength * _resolution);
                }

                heldUntil = Math.Max(Math.Min(sheetEvent.TickEnd, following), sheetEvent.WrittenEnd);
            }
        }

        #region Staff

        /// <summary>
        /// Finds the key signature that needs the fewest accidentals, because charts don't say which key they're in.
        /// </summary>
        /// <param name="parts">The pitches of one or more instruments, which all count the same.</param>
        public static int FindKey(IEnumerable<IEnumerable<float>> parts)
        {
            var counts = new double[12];
            foreach (var part in parts)
            {
                var pitches = part.Where(pitch => pitch >= 0).ToList();
                foreach (float pitch in pitches)
                {
                    counts[Mod((int) Math.Round(pitch), 12)] += 1.0 / pitches.Count;
                }
            }

            int best = 0;
            double bestCount = -1;
            foreach (int key in new[] { 0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5, 6 })
            {
                // Each sharp moves the scale up a fifth
                int tonic = Mod(key * 7, 12);
                double count = StepPitches.Sum(pitch => counts[(tonic + pitch) % 12]);
                if (count > bestCount + 1e-6)
                {
                    best = key;
                    bestCount = count;
                }
            }

            return best;
        }

        /// <summary>The steps of the key signature's sharps or flats, as C = 0, D = 1...</summary>
        public IEnumerable<int> GetKeySteps()
        {
            return Key >= 0 ? SharpOrder.Take(Key) : SharpOrder.Reverse().Take(-Key);
        }

        private int GetKeyAlteration(int stepInOctave)
        {
            return GetKeySteps().Contains(stepInOctave) ? Math.Sign(Key) : 0;
        }

        /// <returns>The place on the staff, and how far the note is raised or lowered from its natural.</returns>
        private (int Step, int Alteration) Spell(int pitch)
        {
            int written = Clef == PartSheetClef.Treble ? pitch : pitch + 12;
            int inOctave = Mod(written, 12);
            int octave = (written - inOctave) / 12;

            // In the key if possible, otherwise as a natural, and otherwise with the kind of accidentals the key has
            int step = -1;
            int alteration = 0;
            for (int i = 0; i < 7; i++)
            {
                int raised = GetKeyAlteration(i);
                if (Mod(StepPitches[i] + raised, 12) == inOctave)
                {
                    (step, alteration) = (i, raised);
                    break;
                }
            }

            if (step < 0)
            {
                step = NaturalSteps[inOctave];
                if (step < 0)
                {
                    alteration = Key < 0 ? -1 : 1;
                    step = NaturalSteps[Mod(inOctave - alteration, 12)];
                }
            }

            // B sharp and C flat are written in the octave next to the one they sound in
            if (StepPitches[step] + alteration - inOctave == 12)
            {
                octave--;
            }
            else if (StepPitches[step] + alteration - inOctave == -12)
            {
                octave++;
            }

            // The bottom line is E in the fourth octave, or G in the second one
            int bottomLine = Clef == PartSheetClef.BassOctaveDown ? 3 * 7 + 4 : 5 * 7 + 2;
            return (octave * 7 + step - bottomLine, alteration);
        }

        /// <returns>The place on the staff of a pitch that can be between two notes.</returns>
        public float GetStep(float pitch)
        {
            int below = (int) Math.Floor(pitch);
            int lower = Spell(below).Step;
            int upper = Spell(below + 1).Step;
            return lower + (upper - lower) * (pitch - below);
        }

        private void PlaceOnStaff(Measure measure)
        {
            // An accidental counts until the end of the measure
            var alterations = new Dictionary<int, int>();
            foreach (var sheetEvent in measure.Groups.SelectMany(group => group.Events))
            {
                foreach (var note in sheetEvent.Notes)
                {
                    note.Accidental = PartSheetAccidental.None;
                    note.IsShifted = false;
                    note.AccidentalColumn = 0;
                    if (note.SlidePitch >= 0)
                    {
                        note.SlideStep = Spell((int) Math.Round(note.SlidePitch)).Step;
                    }

                    if (note.Pitch < 0)
                    {
                        note.Step = 4;
                        continue;
                    }

                    int alteration;
                    (note.Step, alteration) = Spell((int) Math.Round(note.Pitch));
                    LowestStep = Math.Min(LowestStep, note.Step);
                    HighestStep = Math.Max(HighestStep, note.Step);

                    if (!alterations.TryGetValue(note.Step, out int current))
                    {
                        current = GetKeyAlteration(GetStepInOctave(note.Step));
                    }

                    if (alteration != current)
                    {
                        alterations[note.Step] = alteration;
                        note.Accidental = alteration switch
                        {
                            > 0 => PartSheetAccidental.Sharp,
                            < 0 => PartSheetAccidental.Flat,
                            _   => PartSheetAccidental.Natural,
                        };
                    }
                }

                SpreadChord(sheetEvent);
            }
        }

        private int GetStepInOctave(int step)
        {
            return Mod(step + (Clef == PartSheetClef.BassOctaveDown ? 4 : 2), 7);
        }

        private static void SpreadChord(PartSheetEvent sheetEvent)
        {
            sheetEvent.Notes.Sort((a, b) => a.Step.CompareTo(b.Step));
            PartSheetNote previous = null;
            PartSheetNote previousAccidental = null;
            foreach (var note in sheetEvent.Notes)
            {
                // Neighboring notes don't fit on the same side of the stem
                note.IsShifted = previous != null && note.Step - previous.Step <= 1 && !previous.IsShifted;
                previous = note;

                if (note.Accidental == PartSheetAccidental.None)
                {
                    continue;
                }

                if (previousAccidental != null && note.Step - previousAccidental.Step < 6)
                {
                    note.AccidentalColumn = (previousAccidental.AccidentalColumn + 1) % 3;
                }

                previousAccidental = note;
            }
        }

        private static int Mod(int value, int divisor)
        {
            return (value % divisor + divisor) % divisor;
        }

        #endregion
    }
}
