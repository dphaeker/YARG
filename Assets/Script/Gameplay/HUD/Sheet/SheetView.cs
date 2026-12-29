using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD.Sheet
{
    /// <summary>
    /// Shows a player's part as a page of music with a moving cursor, instead of a highway.
    /// This is only a different way of displaying the chart. The engine and scoring are not affected.
    /// </summary>
    public abstract class SheetView : MonoBehaviour
    {
        // The part of the screen the sheets take up when there's nothing next to them
        public const float LEFT          = 0.06f;
        public const float BOTTOM        = 0.04f;
        public const float DEFAULT_RIGHT = 0.94f;
        public const float DEFAULT_TOP   = 0.78f;

        // Where the practice controls are, in the top left
        private const float PRACTICE_LEFT = 0.17f;
        private const float PRACTICE_TOP  = 0.765f;

        // How far into a row to wait before replacing the previous one with upcoming music
        private const float PAGE_TURN_PROGRESS = 0.25f;

        protected const float MARGIN        = 36f;
        protected const float HEADER_HEIGHT = 44f;

        private static readonly Color PaperColor  = new(0.97f, 0.96f, 0.92f, 0.97f);
        private static readonly Color CursorColor = new(0.10f, 0.45f, 0.95f, 0.45f);
        private static readonly Color HeaderColor = new(0.25f, 0.25f, 0.30f);

        private SheetRow[] _rows;
        private int[] _rowStates;
        private int _measuresPerRow;
        private Vector2 _lastSize;

        private SyncTrack _syncTrack;
        private Image _cursor;
        private Texture2D _dotTexture;

        /// <summary>A white circle.</summary>
        protected Sprite DotSprite { get; private set; }

        protected RectTransform Cursor => _cursor.rectTransform;

        protected static T Create<T>(Transform parent) where T : SheetView
        {
            var viewObject = new GameObject(typeof(T).Name, typeof(RectTransform));
            viewObject.transform.SetParent(parent, false);

            // Stay behind the rest of the HUD
            viewObject.transform.SetAsFirstSibling();
            return viewObject.AddComponent<T>();
        }

        /// <param name="area">The part of the screen for this sheet, from 0 to 1.</param>
        /// <param name="measuresPerRow">
        /// For a sheet that's as wide as the screen. The measures stay about as wide in a smaller one, so a line
        /// gets fewer of them.
        /// </param>
        protected void InitializePage(SyncTrack syncTrack, Rect area, int rowCount, int measuresPerRow)
        {
            _syncTrack = syncTrack;
            _measuresPerRow = Math.Max(1,
                Mathf.CeilToInt(Math.Max(1, measuresPerRow) * area.width / (DEFAULT_RIGHT - LEFT) - 0.001f));

            var rect = (RectTransform) transform;
            rect.anchorMin = area.min;
            rect.anchorMax = area.max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var paper = gameObject.AddComponent<Image>();
            paper.color = PaperColor;
            paper.raycastTarget = false;

            _rows = new SheetRow[rowCount];
            _rowStates = new int[rowCount];
            for (int i = 0; i < rowCount; i++)
            {
                var rowObject = new GameObject($"Row {i + 1}", typeof(RectTransform));
                rowObject.transform.SetParent(transform, false);
                _rows[i] = CreateRow(rowObject);
                _rows[i].raycastTarget = false;
            }

            var cursorObject = new GameObject("Cursor", typeof(RectTransform));
            cursorObject.transform.SetParent(transform, false);
            _cursor = cursorObject.AddComponent<Image>();
            _cursor.color = CursorColor;
            _cursor.raycastTarget = false;

            CreateDotSprite();
        }

        protected abstract SheetRow CreateRow(GameObject rowObject);

        protected abstract int FindMeasure(uint tick);

        protected virtual void OnDestroy()
        {
            Destroy(DotSprite);
            Destroy(_dotTexture);
        }

        /// <summary>The area for the sheets when the practice controls need some of it.</summary>
        public static Rect MakeRoomForPracticeControls(Rect area)
        {
            return Rect.MinMaxRect(Mathf.Max(area.xMin, PRACTICE_LEFT), area.yMin, area.xMax,
                Mathf.Min(area.yMax, PRACTICE_TOP));
        }

        // Everything in the header is on the left, because the score box covers the right side
        protected TextMeshProUGUI CreateHeaderText(string objectName, float x, float width)
        {
            var textObject = new GameObject(objectName, typeof(RectTransform));
            textObject.transform.SetParent(transform, false);
            var text = textObject.AddComponent<TextMeshProUGUI>();
            text.raycastTarget = false;
            text.color = HeaderColor;
            text.fontSize = 30f;
            text.alignment = TextAlignmentOptions.Left;
            text.textWrappingMode = TextWrappingModes.NoWrap;

            PlaceInHeader(text.rectTransform, x, new Vector2(width, HEADER_HEIGHT - 6f));
            return text;
        }

        protected Image CreateDot(string objectName, Color dotColor)
        {
            var dotObject = new GameObject(objectName, typeof(RectTransform));
            dotObject.transform.SetParent(transform, false);
            var dot = dotObject.AddComponent<Image>();
            dot.sprite = DotSprite;
            dot.color = dotColor;
            dot.raycastTarget = false;
            return dot;
        }

        protected static void PlaceInHeader(RectTransform rect, float x, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(x, -(HEADER_HEIGHT + 6f) / 2f);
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
            DotSprite = Sprite.Create(_dotTexture, new Rect(0, 0, SIZE, SIZE), Vector2.one / 2f);
        }

        /// <summary>Draws all rows again the next time the cursor moves.</summary>
        protected void Redraw()
        {
            _lastSize = Vector2.zero;
        }

        /// <returns>The row that the cursor is in.</returns>
        protected SheetRow SetTime(double time)
        {
            uint tick = _syncTrack.TimeToTick(Math.Max(0, time));

            var size = ((RectTransform) transform).rect.size;
            bool redraw = size != _lastSize;
            if (redraw)
            {
                _lastSize = size;
                PositionRows(size);
            }

            int measureIndex = FindMeasure(tick);
            int system = measureIndex / _measuresPerRow;
            var currentRow = _rows[system % _rows.Length];
            for (int i = 0; i < _rows.Length - 1; i++)
            {
                ShowSystem(system + i, redraw);
            }

            float cursorX = currentRow.GetCursorX(measureIndex, tick);
            float progress = cursorX / currentRow.rectTransform.rect.width + 0.5f;

            // The notes themselves never move. Once the cursor is well into a row,
            // the row that was just played gets replaced by the next one that isn't on the page yet.
            bool keepPrevious = system > 0 && progress < PAGE_TURN_PROGRESS;
            ShowSystem(keepPrevious ? system - 1 : system + _rows.Length - 1, redraw);

            var rowPosition = currentRow.rectTransform.anchoredPosition;
            Cursor.anchoredPosition = new Vector2(rowPosition.x + cursorX, rowPosition.y);

            for (int i = 0; i < _rows.Length; i++)
            {
                int state = _rows[i].GetNoteStateHash();
                if (redraw || state != _rowStates[i])
                {
                    _rowStates[i] = state;
                    _rows[i].OnNoteStatesChanged();
                }
            }

            return currentRow;
        }

        private void ShowSystem(int system, bool redraw)
        {
            var row = _rows[system % _rows.Length];
            if (redraw || row.System != system)
            {
                row.SetSystem(system, _measuresPerRow);
            }
        }

        private void PositionRows(Vector2 size)
        {
            float rowHeight = (size.y - HEADER_HEIGHT) / _rows.Length;
            for (int i = 0; i < _rows.Length; i++)
            {
                var rowRect = _rows[i].rectTransform;
                rowRect.sizeDelta = new Vector2(size.x - MARGIN * 2f, rowHeight);
                rowRect.anchoredPosition = new Vector2(0f, size.y / 2f - HEADER_HEIGHT - rowHeight * (i + 0.5f));
            }

            Cursor.sizeDelta = new Vector2(rowHeight * 0.04f, rowHeight * 0.92f);
        }
    }
}
