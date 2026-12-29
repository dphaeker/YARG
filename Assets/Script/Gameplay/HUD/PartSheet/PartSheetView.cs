using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Gameplay.HUD.Sheet;
using YARG.Gameplay.Player;
using YARG.Localization;

namespace YARG.Gameplay.HUD.PartSheet
{
    /// <summary>
    /// Shows a guitar, bass or vocal part as a page of tab or notes with a moving cursor, instead of a highway.
    /// </summary>
    public abstract class PartSheetView : SheetView
    {
        private readonly List<PartSheetRow> _rows = new();
        private readonly int[] _lastHeader = { -1, -1 };

        protected GameManager GameManager { get; private set; }
        protected PartSheetLayout Layout { get; private set; }

        private BasePlayer _player;
        private TextMeshProUGUI _header;
        private string _name;

        protected abstract PartSheetNotation Notation { get; }
        protected abstract int StringCount { get; }
        protected virtual bool HasLyrics => false;

        protected void Initialize(GameManager gameManager, BasePlayer player, List<PartSheetEvent> events,
            PartSheetClef clef, Rect area, int rowCount, int measuresPerRow)
        {
            GameManager = gameManager;
            _player = player;
            _name = player.Player.Profile.CurrentInstrument.ToLocalizedName();
            Layout = new PartSheetLayout(gameManager.Chart);
            Layout.SetEvents(events, clef, FindKey(events));
            InitializePage(gameManager.Chart.SyncTrack, area, rowCount, measuresPerRow);
            _header = CreateHeaderText("Header", MARGIN, 600f);
        }

        /// <summary>Everyone in the band plays in the same key, so the vocals and keys help to find it.</summary>
        private int FindKey(List<PartSheetEvent> events)
        {
            var chart = GameManager.Chart;
            var parts = new List<IEnumerable<float>>
            {
                events.SelectMany(sheetEvent => sheetEvent.Notes).Select(note => note.Pitch),
                chart.Vocals.Parts.SelectMany(part => part.NotePhrases)
                    .SelectMany(phrase => phrase.PhraseParentNote.ChildNotes)
                    .Select(note => note.IsPercussion ? -1f : note.Pitch)
            };

            if (chart.ProKeys.TryGetDifficulty(Difficulty.Expert, out var keys))
            {
                // Key 0 is a C
                var pitches = new List<float>();
                foreach (var chord in keys.Notes)
                {
                    foreach (var note in chord.AllNotes)
                    {
                        pitches.Add(note.Key);
                    }
                }

                parts.Add(pitches);
            }

            return PartSheetLayout.FindKey(parts);
        }

        protected override SheetRow CreateRow(GameObject rowObject)
        {
            var row = rowObject.AddComponent<PartSheetRow>();
            row.Initialize(Layout, Notation, StringCount, HasLyrics);
            _rows.Add(row);
            return row;
        }

        protected override int FindMeasure(uint tick) => Layout.FindMeasure(tick);

        /// <summary>Notes before or after these ticks are grayed out.</summary>
        protected void SetPlayableRange(uint start, uint end)
        {
            foreach (var row in _rows)
            {
                row.SetPlayableRange(start, end);
            }
        }

        private void LateUpdate()
        {
            if (_player == null)
            {
                return;
            }

            BeforeDrawing(GameManager.VisualTime);
            AfterDrawing((PartSheetRow) SetTime(GameManager.VisualTime));

            var stats = _player.BaseStats;
            if (stats.ScoreMultiplier != _lastHeader[0] || stats.Combo != _lastHeader[1])
            {
                (_lastHeader[0], _lastHeader[1]) = (stats.ScoreMultiplier, stats.Combo);
                _header.text = $"{_name}   <b>{stats.ScoreMultiplier}x</b>   {stats.Combo}";
            }
        }

        protected abstract void BeforeDrawing(double time);

        protected virtual void AfterDrawing(PartSheetRow currentRow)
        {
        }
    }

    /// <summary>Tab or notes for a real guitar or bass.</summary>
    public class GuitarSheetView : PartSheetView
    {
        private ProGuitarPlayer _player;
        private PartSheetNotation _notation;
        private List<ProGuitarNote> _notes;
        private List<ProGuitarNote> _playableNotes;

        protected override PartSheetNotation Notation => _notation;
        protected override int StringCount => _player.StringCount;

        private PartSheetClef Clef => _player.IsBassPart ? PartSheetClef.BassOctaveDown : PartSheetClef.TrebleOctaveDown;

        // In practice mode, the note track only has the notes of the current section
        private List<ProGuitarNote> CurrentNotes => GameManager.IsPractice ? _player.AllNotes : _player.NoteTrack.Notes;

        public static GuitarSheetView Create(Transform parent, GameManager gameManager, ProGuitarPlayer player,
            PartSheetNotation notation, Rect area, int rowCount, int measuresPerRow)
        {
            var view = Create<GuitarSheetView>(parent);
            view._player = player;
            view._notation = notation;
            view._notes = gameManager.IsPractice ? player.AllNotes : player.NoteTrack.Notes;
            view.Initialize(gameManager, player, view.CreateEvents(view._notes, gameManager.Chart.SyncTrack), view.Clef, area,
                rowCount, measuresPerRow);
            return view;
        }

        private List<PartSheetEvent> CreateEvents(List<ProGuitarNote> notes, SyncTrack syncTrack)
        {
            var events = new List<PartSheetEvent>(notes.Count);
            foreach (var chord in notes)
            {
                var sheetEvent = new PartSheetEvent { Tick = chord.Tick, Time = chord.Time };
                foreach (var note in chord.AllNotes)
                {
                    var sheetNote = new PartSheetNote
                    {
                        Pitch = _player.GetWrittenPitch(note.String, note.Fret),
                        String = note.String,
                        Fret = note.Fret,
                        Source = note,
                    };

                    if (note.IsSlide && note.SlideToFret >= 0 && note.SlideToFret != note.Fret)
                    {
                        sheetNote.SlidePitch = _player.GetWrittenPitch(note.String, note.SlideToFret);
                        sheetNote.SlideTick = note.SlideEndTime > note.Time ? syncTrack.TimeToTick(note.SlideEndTime) : note.TickEnd;
                    }

                    sheetEvent.Notes.Add(sheetNote);
                    sheetEvent.TickEnd = System.Math.Max(sheetEvent.TickEnd, note.TickEnd);
                    sheetEvent.TimeEnd = System.Math.Max(sheetEvent.TimeEnd, note.TimeEnd);
                }

                events.Add(sheetEvent);
            }

            return events;
        }

        protected override void BeforeDrawing(double time)
        {
            // The difficulty can be changed during the song
            var notes = CurrentNotes;
            if (!ReferenceEquals(notes, _notes))
            {
                _notes = notes;
                Layout.SetEvents(CreateEvents(notes, GameManager.Chart.SyncTrack), Clef, Layout.Key);
                Redraw();
            }

            var playable = _player.NoteTrack.Notes;
            if (!ReferenceEquals(playable, _playableNotes))
            {
                _playableNotes = playable;
                SetPlayableRange(playable.Count > 0 ? playable[0].Tick : uint.MaxValue,
                    playable.Count > 0 ? playable[^1].Tick : 0);
            }
        }
    }

    /// <summary>Notes and lyrics for vocals, with a dot at the pitch that everyone is singing.</summary>
    public class VocalSheetView : PartSheetView
    {
        // Singers below this are written an octave up, like tenors are. It's the F below middle C.
        private const float LOW_VOICE = 57f;

        private static readonly Color HittingColor = new(0.08f, 0.68f, 0.25f);
        private static readonly Color SingingColor = new(0.95f, 0.55f, 0.05f);

        private IReadOnlyList<VocalsPlayer> _singers;
        private readonly List<RectTransform> _dots = new();
        private List<PartSheetEvent> _events;
        private double _lastTime;
        private (double Start, double End) _section;

        protected override PartSheetNotation Notation => PartSheetNotation.Staff;
        protected override int StringCount => 0;
        protected override bool HasLyrics => true;

        public static VocalSheetView Create(Transform parent, GameManager gameManager, IReadOnlyList<VocalsPlayer> singers,
            Rect area, int rowCount, int measuresPerRow)
        {
            var view = Create<VocalSheetView>(parent);
            view._singers = singers;
            view._events = CreateEvents(singers[0].SheetPart, gameManager.Chart.Resolution);
            view._lastTime = double.NegativeInfinity;

            var pitches = view._events.SelectMany(sheetEvent => sheetEvent.Notes).Select(note => note.Pitch)
                .Where(pitch => pitch >= 0).OrderBy(pitch => pitch).ToList();
            bool isLow = pitches.Count > 0 && pitches[pitches.Count / 2] < LOW_VOICE;
            view.Initialize(gameManager, singers[0], view._events, isLow ? PartSheetClef.TrebleOctaveDown : PartSheetClef.Treble,
                area, rowCount, measuresPerRow);
            return view;
        }

        private static List<PartSheetEvent> CreateEvents(VocalsPart part, uint resolution)
        {
            var events = new List<PartSheetEvent>();
            foreach (var phrase in part.NotePhrases)
            {
                foreach (var syllable in phrase.PhraseParentNote.ChildNotes)
                {
                    var lyric = phrase.Lyrics.Find(other => other.Tick == syllable.Tick);
                    foreach (var note in syllable.AllNotes)
                    {
                        bool isFirst = ReferenceEquals(note, syllable);
                        var sheetEvent = new PartSheetEvent
                        {
                            Tick = note.Tick,
                            TickEnd = note.TickEnd,
                            Time = note.Time,
                            TimeEnd = note.TimeEnd,
                            Lyric = isFirst ? GetText(lyric) : null,
                            ContinuesPrevious = !isFirst,
                        };
                        sheetEvent.Notes.Add(new PartSheetNote { Pitch = note.IsPercussion ? -1f : note.Pitch });
                        events.Add(sheetEvent);
                    }
                }
            }

            events.Sort((a, b) => a.Tick.CompareTo(b.Tick));
            RoundTicks(events, resolution);
            return events;
        }

        /// <summary>
        /// Singers don't start exactly on the beat, which would be unreadable. So the notes are written on
        /// sixteenths, or on thirty-seconds if two of them would end up in the same place.
        /// </summary>
        private static void RoundTicks(List<PartSheetEvent> events, uint resolution)
        {
            uint grid = resolution / 4;
            uint previous = 0;
            for (int i = 0; i < events.Count; i++)
            {
                var sheetEvent = events[i];
                uint tick = (sheetEvent.Tick + grid / 2) / grid * grid;
                if (i > 0 && tick <= previous)
                {
                    tick = previous + grid / 2;
                }

                sheetEvent.Tick = tick;
                sheetEvent.TickEnd = System.Math.Max(sheetEvent.TickEnd, tick + grid / 2);
                previous = tick;
            }
        }

        private static string GetText(LyricEvent lyric)
        {
            if (lyric == null || lyric.HarmonyHidden)
            {
                return null;
            }

            return lyric.HyphenateWithNext || lyric.JoinWithNext ? lyric.Text.TrimEnd('-') + "-" : lyric.Text;
        }

        protected override void BeforeDrawing(double time)
        {
            if (GameManager.IsPractice && GameManager.PracticeManager.HasSelectedSection)
            {
                var section = (GameManager.PracticeManager.TimeStart, GameManager.PracticeManager.TimeEnd);
                if (section != _section)
                {
                    _section = section;
                    var syncTrack = GameManager.Chart.SyncTrack;
                    SetPlayableRange(syncTrack.TimeToTick(section.TimeStart), syncTrack.TimeToTick(section.TimeEnd));
                }
            }

            if (time < _lastTime)
            {
                // Rewound, or a practice section that starts again
                foreach (var sheetEvent in _events)
                {
                    if (sheetEvent.TimeEnd >= time)
                    {
                        sheetEvent.SungTime = 0;
                        sheetEvent.WasPassed = false;
                    }
                }

                _lastTime = time;
                return;
            }

            bool hitting = _singers[0].SungPitches.Any(sung => sung.IsHitting);
            foreach (var sheetEvent in _events)
            {
                if (sheetEvent.Time > time)
                {
                    break;
                }

                if (sheetEvent.WasPassed)
                {
                    continue;
                }

                if (hitting)
                {
                    double from = System.Math.Max(_lastTime, sheetEvent.Time);
                    sheetEvent.SungTime += System.Math.Max(0, System.Math.Min(time, sheetEvent.TimeEnd) - from);
                }

                sheetEvent.WasPassed = sheetEvent.TimeEnd < time;
            }

            _lastTime = time;
        }

        protected override void AfterDrawing(PartSheetRow currentRow)
        {
            int used = 0;
            foreach (var singer in _singers)
            {
                foreach (var sung in singer.SungPitches)
                {
                    if (used == _dots.Count)
                    {
                        _dots.Add(CreateDot("Sung Pitch", SingingColor).rectTransform);
                    }

                    var dot = _dots[used++];
                    dot.gameObject.SetActive(true);
                    dot.GetComponent<UnityEngine.UI.Image>().color = sung.IsHitting ? HittingColor : SingingColor;
                    dot.sizeDelta = Vector2.one * currentRow.HeadSize;
                    dot.anchoredPosition = new Vector2(Cursor.anchoredPosition.x,
                        currentRow.rectTransform.anchoredPosition.y + currentRow.GetPitchY(sung.Pitch));
                }
            }

            for (int i = used; i < _dots.Count; i++)
            {
                _dots[i].gameObject.SetActive(false);
            }
        }
    }
}
