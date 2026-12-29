using System.Collections.Generic;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD.PartSheet
{
    public enum PartSheetNotation
    {
        /// <summary>One line for each string, with fret numbers.</summary>
        Tab,
        /// <summary>Notes on a staff.</summary>
        Staff,
    }

    public enum PartSheetClef
    {
        Treble,
        /// <summary>Sounds an octave lower than written: for guitars and low voices.</summary>
        TrebleOctaveDown,
        /// <summary>Sounds an octave lower than written: for bass guitars.</summary>
        BassOctaveDown,
    }

    public enum PartSheetNoteState
    {
        Upcoming,
        Hit,
        Missed,
    }

    /// <summary>One fret number or note head.</summary>
    public class PartSheetNote
    {
        /// <summary>The MIDI pitch it sounds at, or -1 if it doesn't have one.</summary>
        public float Pitch = -1f;

        /// <summary>The string from the lowest one up. Only for guitar and bass.</summary>
        public int String;
        public int Fret;

        /// <summary>The guitar note this was made from, which has its techniques.</summary>
        public ProGuitarNote Source;

        /// <summary>For slides: where it lands. The pitch is -1 if the note doesn't slide.</summary>
        public float SlidePitch = -1f;
        public uint SlideTick;

        // Filled in by the layout: the place on the staff (0 is the bottom line, 1 the space above it...)
        public int Step;
        public int SlideStep;
        public PartSheetAccidental Accidental;
        public bool IsShifted;
        public int AccidentalColumn;
    }

    public enum PartSheetAccidental
    {
        None,
        Sharp,
        Flat,
        Natural,
    }

    /// <summary>One or more notes that start at the same time.</summary>
    public class PartSheetEvent
    {
        public uint Tick;
        public uint TickEnd;
        public double Time;
        public double TimeEnd;

        public readonly List<PartSheetNote> Notes = new();

        /// <summary>For vocals: the syllable, or null.</summary>
        public string Lyric;

        /// <summary>For vocals: the same syllable moves on to this pitch, without a new one.</summary>
        public bool ContinuesPrevious;

        /// <summary>Number of flags/beams: 0 = quarter or longer, 1 = eighth, 2 = sixteenth...</summary>
        public int Flags;
        public bool Dotted;

        /// <summary>In quarter notes, for half notes and longer. 0 for shorter ones.</summary>
        public int LongLength;

        /// <summary>Until where the written note goes on. A note held longer than that gets a line.</summary>
        public uint WrittenEnd;

        /// <summary>For vocals: how many seconds of the note were sung right.</summary>
        public double SungTime;

        /// <summary>For vocals: whether the note is over.</summary>
        public bool WasPassed;

        // How much of a sung note has to be right to be shown as hit
        private const double SUNG_SHARE = 0.4;

        public PartSheetNoteState State
        {
            get
            {
                var source = Notes[0].Source?.ParentOrSelf;
                if (source != null)
                {
                    return source.WasHit ? PartSheetNoteState.Hit :
                        source.WasMissed ? PartSheetNoteState.Missed : PartSheetNoteState.Upcoming;
                }

                if (SungTime > 0 && SungTime >= (TimeEnd - Time) * SUNG_SHARE)
                {
                    return PartSheetNoteState.Hit;
                }

                return WasPassed ? PartSheetNoteState.Missed : PartSheetNoteState.Upcoming;
            }
        }
    }

    /// <summary>One beat's worth of notes, which share a beam.</summary>
    public class PartSheetGroup
    {
        public uint Start;
        public uint End;
        public bool IsTriplet;

        public readonly List<PartSheetEvent> Events = new();

        /// <summary>The rest at the start of the beat. Only drawn if <see cref="HasRest"/> is set.</summary>
        public bool HasRest;
        public int  RestFlags;
        public bool RestDotted;
    }
}
