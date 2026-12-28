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
