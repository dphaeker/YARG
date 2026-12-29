using TMPro;
using UnityEngine;

namespace YARG.Gameplay.HUD.Sheet
{
    /// <summary>
    /// Draws one line of sheet music.
    /// </summary>
    public abstract class SheetRow : SheetGraphic
    {
        private const float MEASURE_PADDING      = 1.6f;
        private const float TIME_SIGNATURE_WIDTH = 2.4f;

        private static readonly Vector2[] QuarterRest =
        {
            new(-0.30f, 1.50f), new(0.35f, 0.65f), new(-0.22f, -0.05f), new(0.42f, -0.85f),
            new(-0.22f, -0.80f), new(-0.25f, -1.15f), new(0.10f, -1.60f)
        };

        protected int _firstMeasure;
        protected int _measureCount;

        // Left edge of each measure, and where its first beat is. Both have one extra entry for the end of the row.
        protected float[] _barX;
        protected float[] _beatX;

        public int System { get; private set; } = -1;

        /// <summary>Vertical size of a row, in staff spaces (the distance between two staff lines).</summary>
        protected abstract float RowHeightSpaces { get; }

        /// <summary>Distance from the bottom of the row to the bottom staff line, in staff spaces.</summary>
        protected abstract float StaffBottomSpaces { get; }

        /// <summary>Room for the clef at the start of the row, in staff spaces.</summary>
        protected abstract float ClefWidth { get; }

        protected abstract int MeasureTotal { get; }

        protected abstract SheetMeasure GetMeasureTiming(int index);

        /// <returns>A value that changes whenever something in this row has to be drawn differently.</returns>
        public abstract int GetNoteStateHash();

        /// <summary>Called when that value changed.</summary>
        public virtual void OnNoteStatesChanged()
        {
            SetVerticesDirty();
        }

        protected abstract void UpdateTexts();

        public void SetSystem(int system, int measuresPerRow)
        {
            System = system;
            _firstMeasure = system * measuresPerRow;
            _measureCount = Mathf.Clamp(MeasureTotal - _firstMeasure, 0, measuresPerRow);
            Rebuild(measuresPerRow);
        }

        private void Rebuild(int measuresPerRow)
        {
            var rect = rectTransform.rect;
            _space = rect.height / RowHeightSpaces;
            _barX = new float[_measureCount + 1];
            _beatX = new float[_measureCount + 1];

            float fixedWidth = ClefWidth * _space;
            float totalTicks = 0f;
            for (int i = 0; i < _measureCount; i++)
            {
                var measure = GetMeasureTiming(_firstMeasure + i);
                fixedWidth += GetPadding(measure);
                totalTicks += measure.End - measure.Start;
            }

            // Keep the measures of a shorter last row at a normal width
            float fill = _measureCount / (float) measuresPerRow;
            float tickWidth = totalTicks > 0 ? (rect.width * fill - fixedWidth) / totalTicks : 0f;

            float x = rect.xMin + ClefWidth * _space;
            for (int i = 0; i < _measureCount; i++)
            {
                var measure = GetMeasureTiming(_firstMeasure + i);
                _barX[i] = x;
                _beatX[i] = x + GetPadding(measure);
                x = _beatX[i] + tickWidth * (measure.End - measure.Start);
            }

            _barX[_measureCount] = x;
            _beatX[_measureCount] = x;

            UpdateTexts();
            SetVerticesDirty();
        }

        private float GetPadding(SheetMeasure measure)
        {
            return (MEASURE_PADDING + (measure.ShowTimeSignature ? TIME_SIGNATURE_WIDTH : 0f)) * _space;
        }

        /// <returns>The horizontal position of the given tick, relative to this row's pivot.</returns>
        public float GetCursorX(int measureIndex, double tick)
        {
            int i = Mathf.Clamp(measureIndex - _firstMeasure, 0, Mathf.Max(0, _measureCount - 1));
            var measure = GetMeasureTiming(_firstMeasure + i);
            return measure.GetCursorX(tick, _beatX[i], _barX[i + 1], _beatX[i + 1]);
        }

        protected float GetNoteX(int i, uint tick)
        {
            var measure = GetMeasureTiming(_firstMeasure + i);
            // Early hits can be before the start of their measure
            float progress = ((float) tick - measure.Start) / (measure.End - measure.Start);
            return Mathf.LerpUnclamped(_beatX[i], _barX[i + 1], progress);
        }

        /// <param name="step">0 is the bottom line, 1 is the space above it, and so on.</param>
        protected float GetStepY(float step)
        {
            return rectTransform.rect.yMin + (StaffBottomSpaces + step / 2f) * _space;
        }

        /// <summary>Adds the number, section name and time signature of a measure.</summary>
        protected void AddMeasureTexts(ref int used, int i, float numberStep, float sectionStep, float middleStep = 4f)
        {
            var measure = GetMeasureTiming(_firstMeasure + i);
            AddText(ref used, (_firstMeasure + i + 1).ToString(), _barX[i] + 0.1f * _space, GetStepY(numberStep), 1.1f,
                TextAlignmentOptions.Left, FontStyles.Normal);

            if (measure.Section != null)
            {
                AddText(ref used, measure.Section, _barX[i] + 0.1f * _space, GetStepY(sectionStep), 1.6f,
                    TextAlignmentOptions.Left, FontStyles.Bold);
            }

            if (measure.ShowTimeSignature)
            {
                float x = _barX[i] + 1.6f * _space;
                AddText(ref used, measure.Numerator.ToString(), x, GetStepY(middleStep + 2f), 2.9f,
                    TextAlignmentOptions.Center, FontStyles.Bold);
                AddText(ref used, measure.Denominator.ToString(), x, GetStepY(middleStep - 2f), 2.9f,
                    TextAlignmentOptions.Center, FontStyles.Bold);
            }
        }

        protected void DrawBarLines(float bottom, float top)
        {
            float left = rectTransform.rect.xMin;
            float barThickness = 0.16f * _space;
            DrawRect(left, bottom, left + barThickness, top, InkColor);
            for (int i = 1; i < _barX.Length; i++)
            {
                DrawRect(_barX[i] - barThickness, bottom, _barX[i], top, InkColor);
            }
        }

        protected void DrawRest(float x, int step, int flags, bool dotted)
        {
            float y = GetStepY(step);
            if (flags == 0)
            {
                for (int i = 0; i + 1 < QuarterRest.Length; i++)
                {
                    float thickness = i is 1 ? 0.42f : 0.2f;
                    DrawLine(new Vector2(x, y) + QuarterRest[i] * _space, new Vector2(x, y) + QuarterRest[i + 1] * _space,
                        thickness * _space, InkColor);
                }
            }
            else
            {
                float top = y + 0.7f * _space;
                float slant = 0.28f * _space;
                DrawLine(new Vector2(x + 0.45f * _space, top),
                    new Vector2(x + 0.45f * _space - flags * slant - slant, top - (flags + 0.6f) * _space),
                    0.16f * _space, InkColor);

                for (int i = 0; i < flags; i++)
                {
                    var tip = new Vector2(x + 0.45f * _space - i * slant, top - i * _space);
                    var dot = tip + new Vector2(-0.75f, 0f) * _space;
                    DrawEllipse(dot, 0.24f * _space, 0.24f * _space, 0f, InkColor);
                    DrawLine(dot - new Vector2(0f, 0.15f * _space), tip - new Vector2(0.06f, 0.1f) * _space, 0.14f * _space,
                        InkColor);
                }
            }

            if (dotted)
            {
                DrawEllipse(new Vector2(x + 0.95f * _space, GetStepY(step + 1)), 0.2f * _space, 0.2f * _space, 0f, InkColor);
            }
        }
    }
}
