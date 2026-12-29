using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Core.Input;
using YARG.Gameplay.HUD.Sheet;
using YARG.Gameplay.Player;

namespace YARG.Gameplay.HUD.DrumSheet
{
    /// <summary>
    /// Shows the drum part as a page of sheet music with a moving cursor, instead of a highway.
    /// This is only a different way of displaying the chart. The engine and scoring are not affected.
    /// </summary>
    public class DrumSheetView : SheetView
    {
        private const float COUNTER_START   = 190f;
        private const float COUNTER_SPACING = 120f;
        private const float COUNTER_DOT     = 22f;

        // Stray hits are shown on the staff, but not counted
        private static readonly HitTiming[] CountedTimings = { HitTiming.Perfect, HitTiming.Close, HitTiming.Off };

        private GameManager _gameManager;
        private DrumsPlayer _player;

        private readonly List<DrumSheetRow> _rows = new();
        private SyncTrack _syncTrack;
        private DrumSheetLayout _layout;
        private DrumSheetHits _hits;
        private List<DrumNote> _notes;
        private List<DrumNote> _playableNotes;
        private uint _playableStart;
        private uint _playableEnd;

        // The full drum part, if the chart has one and the player has a full kit
        private SongChart _chart;
        private DrumSheetNotation _notation;
        private Difficulty? _eliteDifficulty;

        private TextMeshProUGUI _header;
        private readonly TextMeshProUGUI[] _counters = new TextMeshProUGUI[CountedTimings.Length];
        private readonly int[] _lastCounts = new int[CountedTimings.Length];
        private int _lastCombo = -1;
        private int _lastMultiplier = -1;

        public static DrumSheetView Create(Transform parent, SongChart chart, Instrument instrument, Rect area,
            int rowCount, int measuresPerRow, double perfectWindow, double closeWindow)
        {
            var view = Create<DrumSheetView>(parent);
            view.Initialize(chart, instrument, area, rowCount, measuresPerRow, perfectWindow, closeWindow);
            return view;
        }

        private void Initialize(SongChart chart, Instrument instrument, Rect area, int rowCount, int measuresPerRow,
            double perfectWindow, double closeWindow)
        {
            _chart = chart;
            _syncTrack = chart.SyncTrack;
            _layout = new DrumSheetLayout(chart);
            _notation = instrument == Instrument.FiveLaneDrums ? DrumSheetNotation.FiveLane : DrumSheetNotation.FourLane;
            if (instrument == Instrument.FourLaneDrums)
            {
                // The difficulty can be changed during the song, so this needs all of them
                foreach (Difficulty difficulty in Enum.GetValues(typeof(Difficulty)))
                {
                    if (chart.ProDrums.TryGetDifficulty(difficulty, out var proTrack))
                    {
                        _layout.AddProNotes(proTrack.Notes);
                    }
                }
            }

            _hits = new DrumSheetHits(_layout, _syncTrack, instrument, perfectWindow, closeWindow);

            InitializePage(_syncTrack, area, rowCount, measuresPerRow);
            _header = CreateHeaderText("Header", MARGIN, COUNTER_START);
            CreateCounters();
        }

        protected override SheetRow CreateRow(GameObject rowObject)
        {
            var row = rowObject.AddComponent<DrumSheetRow>();
            row.Initialize(_layout, _hits, _notation);
            _rows.Add(row);
            return row;
        }

        protected override int FindMeasure(uint tick) => _layout.FindMeasure(tick);

        private void CreateCounters()
        {
            for (int i = 0; i < CountedTimings.Length; i++)
            {
                float x = MARGIN + COUNTER_START + COUNTER_SPACING * i;

                var dot = CreateDot($"{CountedTimings[i]} Dot", DrumSheetRow.GetTimingColor(CountedTimings[i]));
                PlaceInHeader(dot.rectTransform, x, new Vector2(COUNTER_DOT, COUNTER_DOT));

                _counters[i] = CreateHeaderText($"{CountedTimings[i]} Count", x + COUNTER_DOT + 8f, COUNTER_SPACING);
                _counters[i].text = "0";
            }
        }

        protected override void OnDestroy()
        {
            _hits?.StopFollowing();
            if (_player != null)
            {
                _player.InputQueued -= OnInputQueued;
            }

            base.OnDestroy();
        }

        public void FollowPlayer(GameManager gameManager, DrumsPlayer player)
        {
            _gameManager = gameManager;
            _player = player;
            _hits.FollowEngine(player.Engine, player.NoteTrack.Notes, gameManager.SongSpeed);

            // With a full kit, show and check the full drum part instead of the colored lanes
            if (player.Player.Profile.GameMode == GameMode.EliteDrums && !player.Player.Profile.IsBot)
            {
                UseEliteDrumsIfCharted(player.NoteTrack.Difficulty);
                player.InputQueued += OnInputQueued;
            }
        }

        private void LateUpdate()
        {
            if (_player == null)
            {
                return;
            }

            // In practice mode, the note track only has the notes of the current section.
            // The rest of the song should still be on the page though.
            if (_eliteDifficulty != null && _eliteDifficulty != _player.NoteTrack.Difficulty)
            {
                UseEliteDrumsIfCharted(_player.NoteTrack.Difficulty);
            }

            if (_eliteDifficulty == null)
            {
                SetNotes(_gameManager.IsPractice ? _player.AllNotes : _player.NoteTrack.Notes);
            }

            SetPlayableNotes(_player.NoteTrack.Notes);
            _hits.FollowEngine(_player.Engine, _player.NoteTrack.Notes, _gameManager.SongSpeed);
            _hits.UpdateEliteMisses(_player.Engine.CurrentTime, _playableStart, _playableEnd);
            SetTime(_gameManager.VisualTime);
            UpdateHeader();
            UpdateCounters();
        }

        public void SetNotes(List<DrumNote> notes)
        {
            if (ReferenceEquals(notes, _notes))
            {
                return;
            }

            _notes = notes;
            _layout.SetNotes(_layout.CreateSheetNotes(notes), _notation);

            Redraw();
        }

        /// <summary>
        /// Switches to the full drum part (every drum and cymbal as itself), if the chart has one for this
        /// difficulty. Otherwise, goes back to the engine's notes.
        /// </summary>
        private void UseEliteDrumsIfCharted(Difficulty difficulty)
        {
            var eliteNotes = GetEliteNotes(difficulty);
            if (eliteNotes == null)
            {
                if (_eliteDifficulty != null)
                {
                    _eliteDifficulty = null;
                    _notes = null;
                    _playableNotes = null;
                    SetNotation(_chart, _player.NoteTrack.Instrument == Instrument.FiveLaneDrums
                        ? DrumSheetNotation.FiveLane
                        : DrumSheetNotation.FourLane);
                    _hits.UseEliteNotes(null);
                }

                return;
            }

            _eliteDifficulty = difficulty;
            _notes = null;
            _playableNotes = null;
            SetNotation(_chart, DrumSheetNotation.Elite);
            var sheetNotes = DrumSheetLayout.CreateEliteSheetNotes(eliteNotes);
            _layout.SetNotes(sheetNotes, _notation);
            _hits.UseEliteNotes(sheetNotes);
            Redraw();
        }

        private List<EliteDrumNote> GetEliteNotes(Difficulty difficulty)
        {
            // Expert+ only adds double kicks, which charts often leave out
            foreach (var candidate in difficulty == Difficulty.ExpertPlus
                ? new[] { Difficulty.ExpertPlus, Difficulty.Expert }
                : new[] { difficulty })
            {
                if (_chart.EliteDrums.TryGetDifficulty(candidate, out var track) && track.Notes.Count > 0)
                {
                    return track.Notes;
                }
            }

            return null;
        }

        private void SetNotation(SongChart chart, DrumSheetNotation notation)
        {
            _notation = notation;
            foreach (var row in _rows)
            {
                row.Initialize(_layout, _hits, notation);
            }
        }

        private void OnInputQueued(GameInput input)
        {
            _hits.OnEliteInput(input);
        }

        /// <summary>
        /// Notes before or after these ones are grayed out.
        /// </summary>
        private void SetPlayableNotes(List<DrumNote> notes)
        {
            if (ReferenceEquals(notes, _playableNotes))
            {
                return;
            }

            _playableNotes = notes;
            _playableStart = notes.Count > 0 ? notes[0].Tick : uint.MaxValue;
            _playableEnd = notes.Count > 0 ? notes[^1].Tick : 0;
            if (_eliteDifficulty != null && !_gameManager.IsPractice)
            {
                // The full drum part can go on longer than the colored lanes
                _playableStart = 0;
                _playableEnd = uint.MaxValue;
            }

            foreach (var row in _rows)
            {
                row.SetPlayableRange(_playableStart, _playableEnd);
            }
        }

        private void UpdateHeader()
        {
            var stats = _player.BaseStats;
            if (stats.Combo == _lastCombo && stats.ScoreMultiplier == _lastMultiplier)
            {
                return;
            }

            _lastCombo = stats.Combo;
            _lastMultiplier = stats.ScoreMultiplier;
            _header.text = $"<b>{stats.ScoreMultiplier}x</b>   {stats.Combo}";
        }

        private void UpdateCounters()
        {
            for (int i = 0; i < CountedTimings.Length; i++)
            {
                int count = _hits.GetCount(CountedTimings[i]);
                if (count != _lastCounts[i])
                {
                    _lastCounts[i] = count;
                    _counters[i].text = count.ToString();
                }
            }
        }
    }
}
