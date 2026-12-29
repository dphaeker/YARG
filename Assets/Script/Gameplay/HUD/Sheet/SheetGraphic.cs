using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace YARG.Gameplay.HUD.Sheet
{
    /// <summary>
    /// The shapes and texts that sheet music is made of.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public abstract class SheetGraphic : MaskableGraphic
    {
        protected static readonly Color InkColor  = new(0.10f, 0.10f, 0.12f);
        protected static readonly Color GrayColor = new(0.70f, 0.69f, 0.67f);
        protected static readonly Color MissColor = new(0.86f, 0.12f, 0.12f);

        private readonly List<TextMeshProUGUI> _texts = new();
        private readonly List<Vector2> _points = new();
        private readonly Vector2[] _ellipse = new Vector2[20];

        private VertexHelper _mesh;
        private float _feather;

        /// <summary>The distance between two staff lines. Everything else is measured in it.</summary>
        protected float _space;

        protected abstract bool CanDraw { get; }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!CanDraw)
            {
                return;
            }

            _mesh = mesh;
            _feather = 1f / Mathf.Max(0.01f, canvas.scaleFactor);
            Draw();
            _mesh = null;
        }

        protected abstract void Draw();

        protected TextMeshProUGUI AddText(ref int used, string content, float x, float y, float size, TextAlignmentOptions alignment,
            FontStyles style, Color? textColor = null)
        {
            if (used == _texts.Count)
            {
                var textObject = new GameObject("Text", typeof(RectTransform));
                textObject.transform.SetParent(transform, false);
                var newText = textObject.AddComponent<TextMeshProUGUI>();
                newText.raycastTarget = false;
                newText.textWrappingMode = TextWrappingModes.NoWrap;
                newText.overflowMode = TextOverflowModes.Overflow;
                _texts.Add(newText);
            }

            var text = _texts[used++];
            text.gameObject.SetActive(true);
            text.text = content;
            text.color = textColor ?? InkColor;
            text.fontSize = size * _space;
            text.fontStyle = style;
            text.alignment = alignment;

            var textTransform = text.rectTransform;
            textTransform.anchorMin = textTransform.anchorMax = rectTransform.pivot;
            textTransform.pivot = new Vector2(alignment == TextAlignmentOptions.Left ? 0f : 0.5f, 0.5f);
            textTransform.sizeDelta = new Vector2(10f * _space, size * _space);
            textTransform.anchoredPosition = new Vector2(x, y);
            return text;
        }

        protected void HideUnusedTexts(int used)
        {
            for (int i = used; i < _texts.Count; i++)
            {
                _texts[i].gameObject.SetActive(false);
            }
        }

        #region Shapes

        protected void DrawRect(float left, float bottom, float right, float top, Color fill)
        {
            _points.Clear();
            _points.Add(new Vector2(left, bottom));
            _points.Add(new Vector2(right, bottom));
            _points.Add(new Vector2(right, top));
            _points.Add(new Vector2(left, top));
            FillPoints(fill);
        }

        protected void DrawLine(Vector2 from, Vector2 to, float thickness, Color fill)
        {
            var direction = (to - from).normalized;
            var normal = new Vector2(-direction.y, direction.x) * (thickness / 2f);
            _points.Clear();
            _points.Add(from - normal);
            _points.Add(to - normal);
            _points.Add(to + normal);
            _points.Add(from + normal);
            FillPoints(fill);
        }

        protected void DrawRing(Vector2 center, float radius, float thickness, Color fill)
        {
            const int SEGMENTS = 16;
            for (int i = 0; i < SEGMENTS; i++)
            {
                float from = i * Mathf.PI * 2f / SEGMENTS;
                float to = (i + 1.15f) * Mathf.PI * 2f / SEGMENTS;
                DrawLine(center + new Vector2(Mathf.Cos(from), Mathf.Sin(from)) * radius,
                    center + new Vector2(Mathf.Cos(to), Mathf.Sin(to)) * radius, thickness, fill);
            }
        }

        protected void DrawEllipse(Vector2 center, float halfWidth, float halfHeight, float degrees, Color fill)
        {
            float sin = Mathf.Sin(degrees * Mathf.Deg2Rad);
            float cos = Mathf.Cos(degrees * Mathf.Deg2Rad);
            for (int i = 0; i < _ellipse.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / _ellipse.Length;
                float x = Mathf.Cos(angle) * halfWidth;
                float y = Mathf.Sin(angle) * halfHeight;
                _ellipse[i] = center + new Vector2(x * cos - y * sin, x * sin + y * cos);
            }

            _points.Clear();
            _points.AddRange(_ellipse);
            FillPoints(fill);
        }

        /// <summary>
        /// Fills the (convex, counter-clockwise) shape in <see cref="_points"/>.
        /// UI meshes have no anti-aliasing, so the edges are faded out over about a pixel.
        /// </summary>
        private void FillPoints(Color fill)
        {
            int count = _points.Count;
            int start = _mesh.currentVertCount;
            var clear = fill;
            clear.a = 0f;

            for (int i = 0; i < count; i++)
            {
                var previous = _points[(i + count - 1) % count];
                var current = _points[i];
                var next = _points[(i + 1) % count];

                var normalIn = GetOutwardNormal(previous, current);
                var normalOut = GetOutwardNormal(current, next);
                var offset = (normalIn + normalOut) / Mathf.Max(0.2f, 1f + Vector2.Dot(normalIn, normalOut)) * (_feather / 2f);

                _mesh.AddVert(current - offset, fill, Vector2.zero);
                _mesh.AddVert(current + offset, clear, Vector2.zero);
            }

            for (int i = 0; i < count; i++)
            {
                int inner = start + i * 2;
                int nextInner = start + (i + 1) % count * 2;

                if (i > 0 && i < count - 1)
                {
                    _mesh.AddTriangle(start, inner, nextInner);
                }

                _mesh.AddTriangle(inner, inner + 1, nextInner + 1);
                _mesh.AddTriangle(inner, nextInner + 1, nextInner);
            }
        }

        private static Vector2 GetOutwardNormal(Vector2 from, Vector2 to)
        {
            var direction = (to - from).normalized;
            return new Vector2(direction.y, -direction.x);
        }

        #endregion
    }
}
