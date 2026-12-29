using System;
using System.Collections.Generic;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Core.Engine.Drums;
using YARG.Core.Input;

namespace YARG.Gameplay.HUD.DrumSheet
{
    public enum HitTiming
    {
        Perfect,
        Close,
        Off,
        Stray
    }

    /// <summary>
    /// Keeps track of where each pad hit landed compared to the written notes.
    /// </summary>
    public class DrumSheetHits
    {
        public readonly struct Hit
        {
            /// <summary>The closest note. <c>null</c> if the hit wasn't anywhere near one.</summary>
            public readonly DrumSheetNote Note;
            public readonly int Pad;
            public readonly uint Tick;
            public readonly HitTiming Timing;

            public Hit(DrumSheetNote note, int pad, uint tick, HitTiming timing)
            {
                Note = note;
                Pad = pad;
                Tick = tick;
                Timing = timing;
            }
        }

        // The engine rejects hits this far from a note, but they were still meant for it. In seconds.
        private const double OFF_WINDOW = 0.14;

        private static readonly List<Hit> NoHits = new();

        private readonly DrumSheetLayout _layout;
        private readonly SyncTrack _syncTrack;
        private readonly Instrument _instrument;
        private readonly double _perfectWindow;
        private readonly double _closeWindow;

        private readonly Dictionary<int, List<Hit>> _hits = new();
        private readonly int[] _counts = new int[4];

        // Notes that already have a hit which was too far off for the engine
        private readonly HashSet<DrumNote> _attemptedNotes = new();

        private DrumsEngine _engine;
        private List<DrumNote> _notes;
        private double _songSpeed = 1;
        private DrumNote _hitNote;
        private double _lastHitTime = double.MinValue;

        // The full drum part, when the sheet checks hits against it
        private List<DrumSheetNote> _eliteNotes;
        private int _eliteMissIndex;
        private double _lastEliteTime = double.MinValue;

        /// <param name="perfectWindow">The furthest a perfect hit can be from the note, in seconds.</param>
        /// <param name="closeWindow">The furthest a close hit can be from the note, in seconds.</param>
        public DrumSheetHits(DrumSheetLayout layout, SyncTrack syncTrack, Instrument instrument, double perfectWindow,
            double closeWindow)
        {
            _layout = layout;
            _syncTrack = syncTrack;
            _instrument = instrument;
            _perfectWindow = perfectWindow;
            _closeWindow = Math.Max(perfectWindow, closeWindow);
        }

        public int GetCount(HitTiming timing) => _counts[(int) timing];

        public List<Hit> GetHits(int measure) => _hits.TryGetValue(measure, out var hits) ? hits : NoHits;

        /// <summary>
        /// Must be called every frame, since practice mode replaces or resets the engine.
        /// </summary>
        public void FollowEngine(DrumsEngine engine, List<DrumNote> notes, double songSpeed)
        {
            _notes = notes;
            _songSpeed = songSpeed;
            if (!ReferenceEquals(engine, _engine))
            {
                StopFollowing();
                Clear();

                _engine = engine;
                _engine.OnNoteHit += OnNoteHit;
                _engine.OnPadHit += OnPadHit;

                if (_eliteNotes != null)
                {
                    ResetEliteNotes(engine.CurrentTime);
                }
            }

            ClearIfRestarted();
        }

        public void StopFollowing()
        {
            if (_engine == null)
            {
                return;
            }

            _engine.OnNoteHit -= OnNoteHit;
            _engine.OnPadHit -= OnPadHit;
            _engine = null;
        }

        private void ClearIfRestarted()
        {
            // The full drum part keeps track of restarts itself, by the time of the inputs
            if (_eliteNotes != null)
            {
                return;
            }

            if (_engine.CurrentTime < _lastHitTime)
            {
                Clear();
            }
        }

        private void Clear()
        {
            _hits.Clear();
            Array.Clear(_counts, 0, _counts.Length);
            _attemptedNotes.Clear();
            _hitNote = null;
            _lastHitTime = double.MinValue;
        }

        // The engine always calls this right before OnPadHit, which doesn't say which note was hit
        private void OnNoteHit(int index, DrumNote note)
        {
            _hitNote = note;
        }

        private void OnPadHit(DrumsAction action, bool noteWasHit, bool wereBonusPointsAwarded, bool wasOverhitInLane,
            DrumNoteType type, float velocity)
        {
            ClearIfRestarted();

            var note = noteWasHit ? _hitNote : null;
            _hitNote = null;

            // With the full drum part, the sheet checks the kit's own hits instead (see OnEliteInput)
            if (_eliteNotes != null)
            {
                return;
            }

            // Any number of hits is fine during rolls and big rock endings, so there's nothing to compare those to
            if (wasOverhitInLane || _engine.IsCodaActive || (noteWasHit && note == null))
            {
                return;
            }

            double time = _engine.CurrentTime;
            uint tick = _syncTrack.TimeToTick(Math.Max(0, time));
            HitTiming timing;
            if (note != null)
            {
                timing = GetTiming(Math.Abs(time - note.Time) / _songSpeed);
            }
            else
            {
                // Without pro drums, cymbals and toms are the same thing
                note = FindAttemptedNote(GetPad(action, _instrument == Instrument.ProDrums), time);
                timing = note != null ? HitTiming.Off : HitTiming.Stray;
            }

            int pad = note != null ? _layout.GetDisplayPad(note) : GetPad(action, true);
            AddHit(_layout.GetSheetNote(note), note?.Tick, pad, tick, timing, time);
        }

        private void AddHit(DrumSheetNote note, uint? noteTick, int pad, uint tick, HitTiming timing, double time)
        {
            // Keep hits on the same line as their note, even if they were a bit early or late
            int measure = _layout.FindMeasure(noteTick ?? tick);
            if (!_hits.TryGetValue(measure, out var hits))
            {
                _hits.Add(measure, hits = new List<Hit>());
            }

            hits.Add(new Hit(note, pad, tick, timing));
            _counts[(int) timing]++;
            _lastHitTime = time;
        }

        #region Full drum part

        /// <summary>
        /// Checks the hits against the full drum part instead of the engine's notes, so that every drum and
        /// cymbal counts as itself. The engine still plays and scores the song as usual.
        /// </summary>
        public void UseEliteNotes(List<DrumSheetNote> notes)
        {
            _eliteNotes = notes;
            _eliteMissIndex = 0;
            Clear();
        }

        public bool UsesEliteNotes => _eliteNotes != null;

        /// <summary>Call for every input of an Elite Drums profile, with its time in the song.</summary>
        public void OnEliteInput(GameInput input)
        {
            if (_eliteNotes == null || _engine == null || input.Axis <= 0f)
            {
                return;
            }

            int pad = GetElitePad(input.GetAction<EliteDrumsAction>());
            if (pad < 0)
            {
                return;
            }

            // One hit on a kit can come in as both an Elite Drums action and a 4-lane one. The second of those
            // may only hit a note in the same chord (two crashes at once), never the next note on that drum.
            double time = input.Time;
            int group = GetDrumGroup(pad);
            bool isFourLane = input.GetAction<EliteDrumsAction>() >= EliteDrumsAction.FourLaneRedDrum;
            bool maybeSameHit = _lastInputGroup == group && _lastInputWasFourLane != isFourLane &&
                Math.Abs(time - _lastInputTime) < SAME_HIT_TIME;

            _lastInputGroup = group;
            _lastInputWasFourLane = isFourLane;
            _lastInputTime = time;
            ResetEliteIfRestarted(time);
            if (_engine.IsCodaActive)
            {
                return;
            }

            uint tick = _syncTrack.TimeToTick(Math.Max(0, time));
            var note = FindEliteNote(pad, time);
            if (maybeSameHit)
            {
                if (note == null || _lastMatchedNote == null || note.Tick != _lastMatchedNote.Tick)
                {
                    return;
                }
            }

            // Moving the hi-hat pedal to keep time or to close the hi-hat isn't a wrong hit
            if (note == null && pad == (int) EliteDrumNote.EliteDrumPad.HatPedal)
            {
                return;
            }

            _lastMatchedNote = note;
            HitTiming timing;
            if (note != null)
            {
                note.SheetHit = true;
                timing = GetTiming(Math.Abs(time - note.Time) / _songSpeed);
                pad = note.Pad;
            }
            else
            {
                timing = HitTiming.Stray;
            }

            AddHit(note, note?.Tick, pad, tick, timing, time);
        }

        /// <summary>
        /// Marks the notes that went by without being hit. Notes outside of the given ticks aren't played,
        /// so they never count as missed.
        /// </summary>
        public void UpdateEliteMisses(double time, uint playableStart, uint playableEnd)
        {
            if (_eliteNotes == null)
            {
                return;
            }

            ResetEliteIfRestarted(time);
            _lastEliteTime = time;

            double window = OFF_WINDOW * _songSpeed;
            while (_eliteMissIndex < _eliteNotes.Count && _eliteNotes[_eliteMissIndex].Time < time - window)
            {
                foreach (var note in _eliteNotes[_eliteMissIndex].AllNotes)
                {
                    note.SheetMissed = !note.SheetHit && note.Tick >= playableStart && note.Tick <= playableEnd;
                }

                _eliteMissIndex++;
            }
        }

        private void ResetEliteIfRestarted(double time)
        {
            // Practice mode restarts and rewinds go back in time. Everything from there on can be played again.
            if (time >= _lastEliteTime - 0.25)
            {
                return;
            }

            ResetEliteNotes(time);
        }

        private void ResetEliteNotes(double time)
        {
            Clear();
            _lastInputGroup = -1;
            _lastInputTime = double.MinValue;
            _lastMatchedNote = null;
            _eliteMissIndex = 0;
            double window = OFF_WINDOW * _songSpeed;
            foreach (var chord in _eliteNotes)
            {
                bool isPast = chord.Time < time - window;
                foreach (var note in chord.AllNotes)
                {
                    note.SheetHit = false;
                    note.SheetMissed = false;
                }

                if (isPast)
                {
                    _eliteMissIndex++;
                }
            }

            _lastEliteTime = time;
        }

        private DrumSheetNote FindEliteNote(int pad, double time)
        {
            double window = OFF_WINDOW * _songSpeed;
            DrumSheetNote closest = null;

            int low = 0;
            int high = _eliteNotes.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (_eliteNotes[middle].Time < time - window)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            for (int index = low; index < _eliteNotes.Count && _eliteNotes[index].Time <= time + window; index++)
            {
                foreach (var note in _eliteNotes[index].AllNotes)
                {
                    double distance = Math.Abs(note.Time - time);
                    if (IsSameDrum(note.Pad, pad) && !note.SheetHit && distance <= window &&
                        (closest == null || distance < Math.Abs(closest.Time - time)))
                    {
                        closest = note;
                    }
                }
            }

            return closest;
        }

        // Inputs this close together are the same hit
        private const double SAME_HIT_TIME = 0.002;

        private int _lastInputGroup = -1;
        private bool _lastInputWasFourLane;
        private DrumSheetNote _lastMatchedNote;
        private double _lastInputTime = double.MinValue;

        /// <summary>
        /// Any tom counts for any tom, and any crash for any crash: kits don't have the same toms and cymbals
        /// as the chart. Every zone of the hi-hat already comes in as the hi-hat.
        /// </summary>
        private static bool IsSameDrum(int written, int played)
        {
            return GetDrumGroup(written) == GetDrumGroup(played);
        }

        private static int GetDrumGroup(int pad)
        {
            return (EliteDrumNote.EliteDrumPad) pad switch
            {
                EliteDrumNote.EliteDrumPad.RightCrash => (int) EliteDrumNote.EliteDrumPad.LeftCrash,
                EliteDrumNote.EliteDrumPad.Tom2       => (int) EliteDrumNote.EliteDrumPad.Tom1,
                EliteDrumNote.EliteDrumPad.Tom3       => (int) EliteDrumNote.EliteDrumPad.Tom1,
                _                                     => pad
            };
        }

        /// <returns>The pad that was hit, or -1 for inputs that aren't the full kit's own.</returns>
        private static int GetElitePad(EliteDrumsAction action)
        {
            return (int) (action switch
            {
                EliteDrumsAction.Kick             => EliteDrumNote.EliteDrumPad.Kick,
                EliteDrumsAction.EliteStomp       => EliteDrumNote.EliteDrumPad.HatPedal,
                EliteDrumsAction.EliteSplash      => EliteDrumNote.EliteDrumPad.HatPedal,
                EliteDrumsAction.EliteSnare       => EliteDrumNote.EliteDrumPad.Snare,
                EliteDrumsAction.EliteClosedHiHat => EliteDrumNote.EliteDrumPad.HiHat,
                EliteDrumsAction.EliteSizzleHiHat => EliteDrumNote.EliteDrumPad.HiHat,
                EliteDrumsAction.EliteOpenHiHat   => EliteDrumNote.EliteDrumPad.HiHat,
                EliteDrumsAction.EliteLeftCrash   => EliteDrumNote.EliteDrumPad.LeftCrash,
                EliteDrumsAction.EliteTom1        => EliteDrumNote.EliteDrumPad.Tom1,
                EliteDrumsAction.EliteTom2        => EliteDrumNote.EliteDrumPad.Tom2,
                EliteDrumsAction.EliteTom3        => EliteDrumNote.EliteDrumPad.Tom3,
                EliteDrumsAction.EliteRide        => EliteDrumNote.EliteDrumPad.Ride,
                EliteDrumsAction.EliteRightCrash  => EliteDrumNote.EliteDrumPad.RightCrash,

                // Quick Bind sets up the kit's 4-lane actions, so those count as the drums they stand for
                EliteDrumsAction.FourLaneRedDrum      => EliteDrumNote.EliteDrumPad.Snare,
                EliteDrumsAction.FourLaneYellowCymbal => EliteDrumNote.EliteDrumPad.HiHat,
                EliteDrumsAction.FourLaneBlueCymbal   => EliteDrumNote.EliteDrumPad.Ride,
                EliteDrumsAction.FourLaneGreenCymbal  => EliteDrumNote.EliteDrumPad.LeftCrash,
                EliteDrumsAction.FourLaneYellowDrum   => EliteDrumNote.EliteDrumPad.Tom1,
                EliteDrumsAction.FourLaneBlueDrum     => EliteDrumNote.EliteDrumPad.Tom2,
                EliteDrumsAction.FourLaneGreenDrum    => EliteDrumNote.EliteDrumPad.Tom3,
                _                                 => (EliteDrumNote.EliteDrumPad) (-1)
            });
        }

        #endregion

        /// <returns>The closest note that hasn't been played yet, or <c>null</c> if there is none nearby.</returns>
        private DrumNote FindAttemptedNote(int pad, double time)
        {
            double window = OFF_WINDOW * _songSpeed;
            DrumNote closest = null;

            // Notes that are late enough have already been passed by the engine
            int index = Math.Min(_engine.NoteIndex, _notes.Count);
            while (index > 0 && _notes[index - 1].Time >= time - window)
            {
                index--;
            }

            for (; index < _notes.Count && _notes[index].Time <= time + window; index++)
            {
                foreach (var note in _notes[index].AllNotes)
                {
                    double distance = Math.Abs(note.Time - time);
                    if (note.Pad == pad && !note.WasHit && !_attemptedNotes.Contains(note) && distance <= window &&
                        (closest == null || distance < Math.Abs(closest.Time - time)))
                    {
                        closest = note;
                    }
                }
            }

            if (closest != null)
            {
                _attemptedNotes.Add(closest);
            }

            return closest;
        }

        private int GetPad(DrumsAction action, bool isPro)
        {
            if (_instrument == Instrument.FiveLaneDrums)
            {
                return (int) (action switch
                {
                    DrumsAction.RedDrum      => FiveLaneDrumPad.Red,
                    DrumsAction.YellowCymbal => FiveLaneDrumPad.Yellow,
                    DrumsAction.BlueDrum     => FiveLaneDrumPad.Blue,
                    DrumsAction.OrangeCymbal => FiveLaneDrumPad.Orange,
                    DrumsAction.GreenDrum    => FiveLaneDrumPad.Green,
                    _                        => FiveLaneDrumPad.Kick
                });
            }

            return (int) (action switch
            {
                DrumsAction.RedDrum      => FourLaneDrumPad.RedDrum,
                DrumsAction.YellowDrum   => FourLaneDrumPad.YellowDrum,
                DrumsAction.BlueDrum     => FourLaneDrumPad.BlueDrum,
                DrumsAction.GreenDrum    => FourLaneDrumPad.GreenDrum,
                DrumsAction.YellowCymbal => isPro ? FourLaneDrumPad.YellowCymbal : FourLaneDrumPad.YellowDrum,
                DrumsAction.BlueCymbal   => isPro ? FourLaneDrumPad.BlueCymbal : FourLaneDrumPad.BlueDrum,
                DrumsAction.GreenCymbal  => isPro ? FourLaneDrumPad.GreenCymbal : FourLaneDrumPad.GreenDrum,
                _                        => FourLaneDrumPad.Kick
            });
        }

        private HitTiming GetTiming(double difference)
        {
            if (difference <= _perfectWindow)
            {
                return HitTiming.Perfect;
            }

            return difference <= _closeWindow ? HitTiming.Close : HitTiming.Off;
        }
    }
}
