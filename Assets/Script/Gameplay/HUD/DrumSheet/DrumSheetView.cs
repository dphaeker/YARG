using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Core.Input;
using YARG.Gameplay.Player;

namespace YARG.Gameplay.HUD.DrumSheet
{
    /// <summary>
    /// Shows the drum part as a page of sheet music with a moving cursor, instead of a highway.
    /// This is only a different way of displaying the chart. The engine and scoring are not affected.
    /// </summary>
    public class DrumSheetView : MonoBehaviour
    {
        private const int ROW_COUNT = 3;

        // The part of the screen it takes up when there's nothing next to it
        public const float DEFAULT_RIGHT = 0.94f;
        public const float DEFAULT_TOP   = 0.78f;
        private const float LEFT         = 0.06f;

        // How far into a row to wait before replacing the previous one with upcoming music
        private const float PAGE_TURN_PROGRESS = 0.25f;

        private const float MARGIN        = 36f;
        private const float HEADER_HEIGHT = 44f;

        private const float COUNTER_START   = 190f;
        private const float COUNTER_SPACING = 120f;
        private const float COUNTER_DOT     = 22f;

        private static readonly Color PaperColor   = new(0.97f, 0.96f, 0.92f, 0.97f);
        private static readonly Color CursorColor  = new(0.10f, 0.45f, 0.95f, 0.45f);

        // Stray hits are shown on the staff, but not counted
        private static readonly HitTiming[] CountedTimings = { HitTiming.Perfect, HitTiming.Close, HitTiming.Off };
        private static readonly Color HeaderColor  = new(0.25f, 0.25f, 0.30f);

        private readonly DrumSheetRow[] _rows = new DrumSheetRow[ROW_COUNT];
        private readonly int[] _rowStates = new int[ROW_COUNT];

        private GameManager _gameManager;
        private DrumsPlayer _player;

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
        private int _measuresPerRow;

        private Image _cursor;
        private TextMeshProUGUI _header;
        private readonly TextMeshProUGUI[] _counters = new TextMeshProUGUI[CountedTimings.Length];
        private readonly int[] _lastCounts = new int[CountedTimings.Length];
        private Texture2D _dotTexture;
        private Sprite _dotSprite;

        private Vector2 _lastSize;
        private int _lastCombo = -1;
        private int _lastMultiplier = -1;

        public static DrumSheetView Create(Transform parent, SongChart chart, Instrument instrument, int measuresPerRow,
            double perfectWindow, double closeWindow)
        {
            var viewObject = new GameObject("Drum Sheet View", typeof(RectTransform));
            viewObject.transform.SetParent(parent, false);

            // Stay behind the rest of the HUD
            viewObject.transform.SetAsFirstSibling();

            var rect = (RectTransform) viewObject.transform;
            rect.anchorMin = new Vector2(LEFT, 0.04f);
            rect.anchorMax = new Vector2(DEFAULT_RIGHT, DEFAULT_TOP);
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var view = viewObject.AddComponent<DrumSheetView>();
            view.Initialize(chart, instrument, measuresPerRow, perfectWindow, closeWindow);
            return view;
        }

        /// <summary>
        /// Makes room for other things on the screen. The measures stay about as wide as they are on the
        /// whole screen, so a line gets fewer of them.
        /// </summary>
        public void SetArea(float right, float top)
        {
            var rect = (RectTransform) transform;
            rect.anchorMax = new Vector2(right, top);
            _measuresPerRow = Math.Max(1,
                Mathf.CeilToInt(_measuresPerRow * (right - LEFT) / (DEFAULT_RIGHT - LEFT)));
            _lastSize = Vector2.zero;
        }

        private void Initialize(SongChart chart, Instrument instrument, int measuresPerRow, double perfectWindow,
            double closeWindow)
        {
            _chart = chart;
            _syncTrack = chart.SyncTrack;
            _measuresPerRow = Math.Max(1, measuresPerRow);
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

            var paper = gameObject.AddComponent<Image>();
            paper.color = PaperColor;
            paper.raycastTarget = false;

            for (int i = 0; i < ROW_COUNT; i++)
            {
                var rowObject = new GameObject($"Row {i + 1}", typeof(RectTransform));
                rowObject.transform.SetParent(transform, false);
                _rows[i] = rowObject.AddComponent<DrumSheetRow>();
                _rows[i].Initialize(_layout, _hits, _notation);
            }

            var cursorObject = new GameObject("Cursor", typeof(RectTransform));
            cursorObject.transform.SetParent(transform, false);
            _cursor = cursorObject.AddComponent<Image>();
            _cursor.color = CursorColor;
            _cursor.raycastTarget = false;

            // Everything in the header is on the left, because the score box covers the right side
            _header = CreateHeaderText("Header", MARGIN);
            CreateCounters();
        }

        private TextMeshProUGUI CreateHeaderText(string objectName, float x)
        {
            var textObject = new GameObject(objectName, typeof(RectTransform));
            textObject.transform.SetParent(transform, false);
            var text = textObject.AddComponent<TextMeshProUGUI>();
            text.raycastTarget = false;
            text.color = HeaderColor;
            text.fontSize = 30f;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;

            PlaceInHeader(text.rectTransform, x, new Vector2(COUNTER_SPACING, HEADER_HEIGHT - 6f));
            return text;
        }

        private static void PlaceInHeader(RectTransform rect, float x, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(x, -(HEADER_HEIGHT + 6f) / 2f);
        }

        private void CreateCounters()
        {
            CreateDotSprite();
            for (int i = 0; i < CountedTimings.Length; i++)
            {
                float x = MARGIN + COUNTER_START + COUNTER_SPACING * i;

                var dotObject = new GameObject($"{CountedTimings[i]} Dot", typeof(RectTransform));
                dotObject.transform.SetParent(transform, false);
                var dot = dotObject.AddComponent<Image>();
                dot.sprite = _dotSprite;
                dot.color = DrumSheetRow.GetTimingColor(CountedTimings[i]);
                dot.raycastTarget = false;
                PlaceInHeader(dot.rectTransform, x, new Vector2(COUNTER_DOT, COUNTER_DOT));

                _counters[i] = CreateHeaderText($"{CountedTimings[i]} Count", x + COUNTER_DOT + 8f);
                _counters[i].text = "0";
            }
        }

        private void CreateDotSprite()
        {
            const int SIZE = 64;
            _dotTexture = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, true);
            var center = new Vector2(SIZE - 1, SIZE - 1) / 2f;
            for (int y = 0; y < SIZE; y++)
            {
                for (int x = 0; x < SIZE; x++)
                {
                    float alpha = Mathf.Clamp01(SIZE / 2f - 1f - Vector2.Distance(new Vector2(x, y), center));
                    _dotTexture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            _dotTexture.Apply();
            _dotSprite = Sprite.Create(_dotTexture, new Rect(0, 0, SIZE, SIZE), Vector2.one / 2f);
        }

        private void OnDestroy()
        {
            _hits?.StopFollowing();
            if (_player != null)
            {
                _player.InputQueued -= OnInputQueued;
            }

            Destroy(_dotSprite);
            Destroy(_dotTexture);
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

            if (gameManager.IsPractice)
            {
                // Make room for the practice controls in the top left
                var rect = (RectTransform) transform;
                rect.anchorMin = new Vector2(0.17f, rect.anchorMin.y);
                rect.anchorMax = new Vector2(rect.anchorMax.x, Mathf.Min(rect.anchorMax.y, 0.765f));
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

            // Force the rows to be redrawn
            _lastSize = Vector2.zero;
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
            _lastSize = Vector2.zero;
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

        public void SetTime(double time)
        {
            uint tick = _syncTrack.TimeToTick(Math.Max(0, time));

            var size = ((RectTransform) transform).rect.size;
            bool redraw = size != _lastSize;
            if (redraw)
            {
                _lastSize = size;
                PositionRows(size);
            }

            int measureIndex = _layout.FindMeasure(tick);
            int system = measureIndex / _measuresPerRow;
            var currentRow = _rows[system % ROW_COUNT];
            ShowSystem(system, redraw);
            ShowSystem(system + 1, redraw);

            float cursorX = currentRow.GetCursorX(measureIndex, tick);
            float progress = cursorX / currentRow.rectTransform.rect.width + 0.5f;

            // The notes themselves never move. Once the cursor is well into a row,
            // the row that was just played gets replaced by the one after the next.
            bool keepPrevious = system > 0 && progress < PAGE_TURN_PROGRESS;
            ShowSystem(keepPrevious ? system - 1 : system + 2, redraw);

            var cursorRect = _cursor.rectTransform;
            var rowPosition = currentRow.rectTransform.anchoredPosition;
            cursorRect.anchoredPosition = new Vector2(rowPosition.x + cursorX, rowPosition.y);

            for (int i = 0; i < ROW_COUNT; i++)
            {
                int state = _rows[i].GetNoteStateHash();
                if (state != _rowStates[i])
                {
                    _rowStates[i] = state;
                    _rows[i].SetVerticesDirty();
                }
            }
        }

        private void ShowSystem(int system, bool redraw)
        {
            var row = _rows[system % ROW_COUNT];
            if (redraw || row.System != system)
            {
                row.SetSystem(system, _measuresPerRow);
            }
        }

        private void PositionRows(Vector2 size)
        {
            float rowHeight = (size.y - HEADER_HEIGHT) / ROW_COUNT;
            for (int i = 0; i < ROW_COUNT; i++)
            {
                var rowRect = _rows[i].rectTransform;
                rowRect.sizeDelta = new Vector2(size.x - MARGIN * 2f, rowHeight);
                rowRect.anchoredPosition = new Vector2(0f, size.y / 2f - HEADER_HEIGHT - rowHeight * (i + 0.5f));
            }

            _cursor.rectTransform.sizeDelta = new Vector2(rowHeight * 0.04f, rowHeight * 0.92f);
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
