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
            public readonly DrumNote Note;
            public readonly int Pad;
            public readonly uint Tick;
            public readonly HitTiming Timing;

            public Hit(DrumNote note, int pad, uint tick, HitTiming timing)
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

            // Keep hits on the same line as their note, even if they were a bit early or late
            int measure = _layout.FindMeasure(note?.Tick ?? tick);
            if (!_hits.TryGetValue(measure, out var hits))
            {
                _hits.Add(measure, hits = new List<Hit>());
            }

            hits.Add(new Hit(note, pad, tick, timing));
            _counts[(int) timing]++;
            _lastHitTime = time;
        }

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
