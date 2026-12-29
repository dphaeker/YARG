using System.Collections.Generic;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD.DrumSheet
{
    /// <summary>
    /// How the pads of a chart are written on the staff.
    /// </summary>
    public enum DrumSheetNotation
    {
        /// <summary>Pads are <see cref="FourLaneDrumPad"/>s.</summary>
        FourLane,
        /// <summary>Pads are <see cref="FiveLaneDrumPad"/>s.</summary>
        FiveLane,
        /// <summary>Pads are <see cref="EliteDrumNote.EliteDrumPad"/>s: every drum and cymbal of a real kit.</summary>
        Elite
    }

    /// <summary>
    /// Where each pad goes on the staff.
    /// </summary>
    public static class DrumSheetStaff
    {
        /// <returns>Whether the pad is written with its stem up. That's every cymbal, except the hi-hat pedal.</returns>
        public static bool IsUpperVoice(DrumSheetNotation notation, int pad)
        {
            var (step, isCymbal) = GetPosition(notation, pad);
            return isCymbal && step > 0;
        }

        /// <returns>
        /// The position on the staff, where 0 is the bottom line, 1 is the space above it, and so on.
        /// </returns>
        public static (int Step, bool IsCymbal) GetPosition(DrumSheetNotation notation, int pad)
        {
            if (notation == DrumSheetNotation.Elite)
            {
                // Standard drum notation: cymbals as x above the staff, toms in the spaces and lines around the snare
                return (EliteDrumNote.EliteDrumPad) pad switch
                {
                    EliteDrumNote.EliteDrumPad.HatPedal   => (-1, true),
                    EliteDrumNote.EliteDrumPad.Kick       => (1, false),
                    EliteDrumNote.EliteDrumPad.Snare      => (5, false),
                    EliteDrumNote.EliteDrumPad.HiHat      => (9, true),
                    EliteDrumNote.EliteDrumPad.LeftCrash  => (10, true),
                    EliteDrumNote.EliteDrumPad.Tom1       => (7, false),
                    EliteDrumNote.EliteDrumPad.Tom2       => (6, false),
                    EliteDrumNote.EliteDrumPad.Tom3       => (3, false),
                    EliteDrumNote.EliteDrumPad.Ride       => (8, true),
                    EliteDrumNote.EliteDrumPad.RightCrash => (11, true),
                    _                                     => (1, false)
                };
            }

            if (notation == DrumSheetNotation.FiveLane)
            {
                return (FiveLaneDrumPad) pad switch
                {
                    FiveLaneDrumPad.Red    => (5, false),
                    FiveLaneDrumPad.Yellow => (9, true),
                    FiveLaneDrumPad.Blue   => (7, false),
                    FiveLaneDrumPad.Orange => (10, true),
                    FiveLaneDrumPad.Green  => (3, false),
                    _                      => (1, false)
                };
            }

            return (FourLaneDrumPad) pad switch
            {
                FourLaneDrumPad.RedDrum      => (5, false),
                FourLaneDrumPad.YellowDrum   => (7, false),
                FourLaneDrumPad.BlueDrum     => (6, false),
                FourLaneDrumPad.GreenDrum    => (3, false),
                FourLaneDrumPad.YellowCymbal => (9, true),
                FourLaneDrumPad.BlueCymbal   => (8, true),
                FourLaneDrumPad.GreenCymbal  => (10, true),
                _                            => (1, false)
            };
        }
    }

    /// <summary>
    /// One written note (or chord) on the sheet. It comes either from the engine's chart, or from the
    /// Elite Drums chart, which the engine doesn't play but which has the real drum part.
    /// </summary>
    public class DrumSheetNote
    {
        public uint Tick;
        public double Time;

        /// <summary>The pad the note is written as, in the sheet's <see cref="DrumSheetNotation"/>.</summary>
        public int Pad;

        public bool IsGhost;
        public bool IsAccent;
        public bool IsOpenHiHat;

        /// <summary>The engine's note, if this note is played by the engine.</summary>
        public DrumNote Source;

        /// <summary>For notes the engine doesn't play, which the sheet keeps track of itself.</summary>
        public bool SheetHit;
        public bool SheetMissed;

        public bool WasHit => Source?.WasHit ?? SheetHit;
        public bool WasMissed => Source?.WasMissed ?? SheetMissed;

        public DrumSheetNote Parent;
        private readonly List<DrumSheetNote> _chord = new();

        public DrumSheetNote ParentOrSelf => Parent ?? this;

        /// <summary>This note and the notes played at the same time. Only filled in for the first note.</summary>
        public List<DrumSheetNote> AllNotes => ParentOrSelf._chord;

        public DrumSheetNote()
        {
            _chord.Add(this);
        }

        public void AddChildNote(DrumSheetNote note)
        {
            note.Parent = this;
            _chord.Add(note);
        }
    }
}
