using System;
using System.Collections.Generic;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD.Sheet
{
    /// <summary>One measure of the song.</summary>
    public class SheetMeasure
    {
        public uint Start;
        public uint End;
        public uint Numerator;
        public uint Denominator;
        public bool ShowTimeSignature;
        public string Section;

        public bool IsEmpty = true;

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

    /// <summary>
    /// Splits a song into measures, and finds out how long notes and rests are written.
    /// </summary>
    public abstract class SheetLayout<TMeasure> where TMeasure : SheetMeasure, new()
    {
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

        protected readonly uint _resolution;

        public List<TMeasure> Measures { get; } = new();

        protected SheetLayout(SongChart chart)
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

                    Measures.Add(new TMeasure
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

        protected uint GetGroupLength(SheetMeasure measure)
        {
            // 6/8, 9/8, 12/8... are felt in dotted quarters, everything else in quarters
            bool isCompound = measure.Denominator == 8 && measure.Numerator % 3 == 0;
            return isCompound ? _resolution * 3 / 2 : _resolution;
        }

        protected bool TryGetRest(uint start, uint firstTick, bool isTriplet, out int flags, out bool dotted)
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

        protected static bool IsOnGrid(double position, int divisions)
        {
            double scaled = position * divisions;
            return Math.Abs(scaled - Math.Round(scaled)) < 0.05;
        }

        protected static (int Flags, bool Dotted) GetValue(double length, bool isTriplet)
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
