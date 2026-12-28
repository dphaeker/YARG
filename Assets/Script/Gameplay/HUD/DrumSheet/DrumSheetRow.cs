using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD.DrumSheet
{
    /// <summary>
    /// Draws one line of drum sheet music.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class DrumSheetRow : MaskableGraphic
    {
        // Vertical size of a row, in staff spaces (the distance between two staff lines)
        private const float ROW_HEIGHT_SPACES = 12.5f;
        // Distance from the bottom of the row to the bottom staff line, in staff spaces
        private const float STAFF_BOTTOM_SPACES = 2f;

        private const float CLEF_WIDTH           = 3f;
        private const float MEASURE_PADDING      = 1.6f;
        private const float TIME_SIGNATURE_WIDTH = 2.4f;

        private const float HEAD_HALF_WIDTH  = 0.62f;
        private const float HEAD_HALF_HEIGHT = 0.46f;
        private const float HEAD_SHIFT       = HEAD_HALF_WIDTH * 2f - 0.1f;

        private const int STEM_STEPS       = 7;
        private const int LOWEST_BEAM_STEP = 14;

        private static readonly Color InkColor  = new(0.10f, 0.10f, 0.12f);
        private static readonly Color GrayColor = new(0.70f, 0.69f, 0.67f);
        private static readonly Color MissColor = new(0.86f, 0.12f, 0.12f);

        private const float HIT_RADIUS  = 0.36f;
        private const float HIT_OUTLINE = 0.07f;

        private static readonly Color HitOutlineColor = new(1f, 1f, 1f, 0.9f);

        private static readonly Vector2[] QuarterRest =
        {
            new(-0.30f, 1.50f), new(0.35f, 0.65f), new(-0.22f, -0.05f), new(0.42f, -0.85f),
            new(-0.22f, -0.80f), new(-0.25f, -1.15f), new(0.10f, -1.60f)
        };

        private readonly List<TextMeshProUGUI> _texts = new();
        private readonly Vector2[] _ellipse = new Vector2[20];

        // Scratch buffers for the mesh building functions
        private readonly List<Vector2> _points = new();

        private DrumSheetLayout _layout;
        private DrumSheetHits _hits;
        private DrumSheetNotation _notation;
        private int _firstMeasure;
        private int _measureCount;

        // Ticks of the first and last note that can be played
        private uint _playableStart;
        private uint _playableEnd = uint.MaxValue;

        // Left edge of each measure, and where its first beat is. Both have one extra entry for the end of the row.
        private float[] _barX;
        private float[] _beatX;

        private VertexHelper _mesh;
        private float _space;
        private float _feather;

        public int System { get; private set; } = -1;

        public void Initialize(DrumSheetLayout layout, DrumSheetHits hits, DrumSheetNotation notation)
        {
            _layout = layout;
            _hits = hits;
            _notation = notation;
            raycastTarget = false;
        }

        public void SetPlayableRange(uint start, uint end)
        {
            _playableStart = start;
            _playableEnd = end;
            SetVerticesDirty();
        }

        private bool IsPlayable(DrumSheetLayout.Onset onset)
        {
            return onset.Tick >= _playableStart && onset.Tick <= _playableEnd;
        }

        public void SetSystem(int system, int measuresPerRow)
        {
            System = system;
            _firstMeasure = system * measuresPerRow;
            _measureCount = Mathf.Clamp(_layout.Measures.Count - _firstMeasure, 0, measuresPerRow);
            Rebuild(measuresPerRow);
        }

        private void Rebuild(int measuresPerRow)
        {
            var rect = rectTransform.rect;
            _space = rect.height / ROW_HEIGHT_SPACES;
            _barX = new float[_measureCount + 1];
            _beatX = new float[_measureCount + 1];

            float fixedWidth = CLEF_WIDTH * _space;
            float totalTicks = 0f;
            for (int i = 0; i < _measureCount; i++)
            {
                var measure = _layout.Measures[_firstMeasure + i];
                fixedWidth += GetPadding(measure);
                totalTicks += measure.End - measure.Start;
            }

            // Keep the measures of a shorter last row at a normal width
            float fill = _measureCount / (float) measuresPerRow;
            float tickWidth = totalTicks > 0 ? (rect.width * fill - fixedWidth) / totalTicks : 0f;

            float x = rect.xMin + CLEF_WIDTH * _space;
            for (int i = 0; i < _measureCount; i++)
            {
                var measure = _layout.Measures[_firstMeasure + i];
                _barX[i] = x;
                _beatX[i] = x + GetPadding(measure);
                x = _beatX[i] + tickWidth * (measure.End - measure.Start);
            }

            _barX[_measureCount] = x;
            _beatX[_measureCount] = x;

            UpdateTexts();
            SetVerticesDirty();
        }

        private float GetPadding(DrumSheetLayout.Measure measure)
        {
            return (MEASURE_PADDING + (measure.ShowTimeSignature ? TIME_SIGNATURE_WIDTH : 0f)) * _space;
        }

        /// <returns>The horizontal position of the given tick, relative to this row's pivot.</returns>
        public float GetCursorX(int measureIndex, double tick)
        {
            int i = Mathf.Clamp(measureIndex - _firstMeasure, 0, Mathf.Max(0, _measureCount - 1));
            var measure = _layout.Measures[_firstMeasure + i];
            return measure.GetCursorX(tick, _beatX[i], _barX[i + 1], _beatX[i + 1]);
        }

        private float GetNoteX(int i, uint tick)
        {
            var measure = _layout.Measures[_firstMeasure + i];
            // Early hits can be before the start of their measure
            float progress = ((float) tick - measure.Start) / (measure.End - measure.Start);
            return Mathf.LerpUnclamped(_beatX[i], _barX[i + 1], progress);
        }

        private float GetStepY(float step)
        {
            return rectTransform.rect.yMin + (STAFF_BOTTOM_SPACES + step / 2f) * _space;
        }

        /// <returns>A value that changes whenever a note in this row gets missed, or a hit gets added to it.</returns>
        public int GetNoteStateHash()
        {
            int hash = 17;
            for (int i = 0; i < _measureCount; i++)
            {
                hash = unchecked(hash * 31 + _hits.GetHits(_firstMeasure + i).Count);
                foreach (var group in _layout.Measures[_firstMeasure + i].Groups)
                {
                    foreach (var onset in group.Onsets)
                    {
                        foreach (var note in onset.Note.AllNotes)
                        {
                            hash = unchecked(hash * 31 + (note.WasMissed ? 1 : 0));
                        }
                    }
                }
            }

            return hash;
        }

        #region Text

        private void UpdateTexts()
        {
            int used = 0;
            for (int i = 0; i < _measureCount; i++)
            {
                var measure = _layout.Measures[_firstMeasure + i];

                AddText(ref used, (_firstMeasure + i + 1).ToString(), _barX[i] + 0.1f * _space, GetStepY(-1.8f), 1.1f,
                    TextAlignmentOptions.Left, FontStyles.Normal);

                if (measure.Section != null)
                {
                    AddText(ref used, measure.Section, _barX[i] + 0.1f * _space, GetStepY(19f), 1.6f,
                        TextAlignmentOptions.Left, FontStyles.Bold);
                }

                if (measure.ShowTimeSignature)
                {
                    float x = _barX[i] + 1.6f * _space;
                    AddText(ref used, measure.Numerator.ToString(), x, GetStepY(6f), 2.9f,
                        TextAlignmentOptions.Center, FontStyles.Bold);
                    AddText(ref used, measure.Denominator.ToString(), x, GetStepY(2f), 2.9f,
                        TextAlignmentOptions.Center, FontStyles.Bold);
                }

                foreach (var group in measure.Groups)
                {
                    if (!group.IsTriplet)
                    {
                        continue;
                    }

                    float middle = (GetNoteX(i, group.Start) + GetNoteX(i, group.Onsets[^1].Tick)) / 2f;
                    AddText(ref used, "3", middle + HEAD_HALF_WIDTH * _space, GetStepY(GetBeamStep(group) + 1.8f), 1.4f,
                        TextAlignmentOptions.Center, FontStyles.Italic);
                }
            }

            for (int i = used; i < _texts.Count; i++)
            {
                _texts[i].gameObject.SetActive(false);
            }
        }

        private void AddText(ref int used, string content, float x, float y, float size, TextAlignmentOptions alignment,
            FontStyles style)
        {
            if (used == _texts.Count)
            {
                var textObject = new GameObject("Text", typeof(RectTransform));
                textObject.transform.SetParent(transform, false);
                var newText = textObject.AddComponent<TextMeshProUGUI>();
                newText.raycastTarget = false;
                newText.textWrappingMode = TextWrappingModes.NoWrap;
                newText.overflowMode = TextOverflowModes.Overflow;
                newText.color = InkColor;
                _texts.Add(newText);
            }

            var text = _texts[used++];
            text.gameObject.SetActive(true);
            text.text = content;
            text.fontSize = size * _space;
            text.fontStyle = style;
            text.alignment = alignment;

            var textTransform = text.rectTransform;
            textTransform.anchorMin = textTransform.anchorMax = rectTransform.pivot;
            textTransform.pivot = new Vector2(alignment == TextAlignmentOptions.Left ? 0f : 0.5f, 0.5f);
            textTransform.sizeDelta = new Vector2(10f * _space, size * _space);
            textTransform.anchoredPosition = new Vector2(x, y);
        }

        #endregion

        #region Drawing

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_layout == null || _barX == null || _measureCount == 0)
            {
                return;
            }

            _mesh = mesh;
            _feather = 1f / Mathf.Max(0.01f, canvas.scaleFactor);

            DrawStaff();
            for (int i = 0; i < _measureCount; i++)
            {
                DrawMeasure(i);
            }

            // Hits go on top of everything else
            for (int i = 0; i < _measureCount; i++)
            {
                DrawHits(i);
            }

            _mesh = null;
        }

        private void DrawStaff()
        {
            float left = rectTransform.rect.xMin;
            float right = _barX[^1];
            float thickness = 0.11f * _space;

            for (int line = 0; line < 5; line++)
            {
                float y = GetStepY(line * 2);
                DrawRect(left, y - thickness / 2f, right, y + thickness / 2f, InkColor);
            }

            // Percussion clef
            float clefX = left + 0.9f * _space;
            DrawRect(clefX, GetStepY(2), clefX + 0.35f * _space, GetStepY(6), InkColor);
            DrawRect(clefX + 0.7f * _space, GetStepY(2), clefX + 1.05f * _space, GetStepY(6), InkColor);

            // Bar lines
            float barThickness = 0.16f * _space;
            DrawRect(left, GetStepY(0), left + barThickness, GetStepY(8), InkColor);
            for (int i = 1; i < _barX.Length; i++)
            {
                DrawRect(_barX[i] - barThickness, GetStepY(0), _barX[i], GetStepY(8), InkColor);
            }
        }

        private void DrawMeasure(int i)
        {
            var measure = _layout.Measures[_firstMeasure + i];
            if (measure.IsEmpty)
            {
                // Whole measure rest, which hangs from the fourth line
                float middle = (_beatX[i] + _barX[i + 1]) / 2f;
                DrawRect(middle - 0.7f * _space, GetStepY(5), middle + 0.7f * _space, GetStepY(6), InkColor);
                return;
            }

            foreach (var group in measure.Groups)
            {
                if (group.HasRest)
                {
                    DrawRest(GetNoteX(i, group.Start), group.RestFlags, group.RestDotted);
                }

                DrawGroup(i, group);
            }
        }

        private void DrawHits(int i)
        {
            foreach (var hit in _hits.GetHits(_firstMeasure + i))
            {
                int step = GetStaffPosition(hit.Pad).Step;
                float x = GetNoteX(i, hit.Tick);
                if (hit.Note != null && IsShifted(hit.Note.ParentOrSelf, step))
                {
                    x += HEAD_SHIFT * _space;
                }

                var center = new Vector2(x, GetStepY(step));
                float radius = HIT_RADIUS * _space;
                float outline = radius + HIT_OUTLINE * _space;
                DrawEllipse(center, outline, outline, 0f, HitOutlineColor);
                DrawEllipse(center, radius, radius, 0f, GetTimingColor(hit.Timing));
            }
        }

        public static Color GetTimingColor(HitTiming timing)
        {
            return timing switch
            {
                HitTiming.Perfect => new Color(0.58f, 0.16f, 0.88f),
                HitTiming.Close   => new Color(0.08f, 0.68f, 0.25f),
                HitTiming.Off     => new Color(0.97f, 0.74f, 0.02f),
                _                 => new Color(0.62f, 0.62f, 0.64f)
            };
        }

        private void DrawRest(float x, int flags, bool dotted)
        {
            float y = GetStepY(4);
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
                DrawEllipse(new Vector2(x + 0.95f * _space, GetStepY(5)), 0.2f * _space, 0.2f * _space, 0f, InkColor);
            }
        }

        private void DrawGroup(int measureIndex, DrumSheetLayout.Group group)
        {
            var onsets = group.Onsets;
            if (onsets.Count == 0)
            {
                return;
            }

            float beamY = GetStepY(GetBeamStep(group));
            float stemThickness = 0.14f * _space;
            float beamThickness = 0.5f * _space;
            float beamSpacing = 0.78f * _space;

            for (int i = 0; i < onsets.Count; i++)
            {
                var onset = onsets[i];
                float x = GetNoteX(measureIndex, onset.Tick);
                var stemColor = IsPlayable(onset) ? InkColor : GrayColor;
                float stemX = x + (HEAD_HALF_WIDTH - 0.07f) * _space;

                int lowest = DrawHeads(group, onset, x);
                DrawRect(stemX - stemThickness / 2f, GetStepY(lowest), stemX + stemThickness / 2f, beamY, stemColor);

                bool hasPrevious = i > 0 && onsets[i - 1].Flags > 0;
                bool hasNext = i + 1 < onsets.Count && onsets[i + 1].Flags > 0;
                float nextStemX = i + 1 < onsets.Count
                    ? GetNoteX(measureIndex, onsets[i + 1].Tick) + (HEAD_HALF_WIDTH - 0.07f) * _space
                    : 0f;

                for (int level = 0; level < onset.Flags; level++)
                {
                    float y = beamY - level * beamSpacing;
                    if (!hasPrevious && !hasNext)
                    {
                        // Nothing to connect to, so draw a flag
                        DrawLine(new Vector2(stemX, y - 0.1f * _space), new Vector2(stemX + 0.8f * _space, y - 1.1f * _space),
                            0.3f * _space, stemColor);
                        continue;
                    }

                    if (hasNext && onsets[i + 1].Flags > level)
                    {
                        DrawRect(stemX - stemThickness / 2f, y - beamThickness, nextStemX + stemThickness / 2f, y, stemColor);
                    }
                    else if (!hasPrevious || onsets[i - 1].Flags <= level)
                    {
                        // Short beam that only belongs to this note
                        float stub = (hasPrevious ? -1f : 1f) * 0.9f * _space;
                        DrawRect(Mathf.Min(stemX, stemX + stub), y - beamThickness, Mathf.Max(stemX, stemX + stub), y, stemColor);
                    }
                }
            }
        }

        /// <returns>The staff step of the lowest note.</returns>
        private int DrawHeads(DrumSheetLayout.Group group, DrumSheetLayout.Onset onset, float x)
        {
            int lowest = int.MaxValue;
            foreach (var note in onset.Note.AllNotes)
            {
                var (step, isCymbal) = GetStaffPosition(note.Pad);
                lowest = Mathf.Min(lowest, step);

                // Neighboring notes don't fit on the same side of the stem
                float headX = x;
                if (IsShifted(onset.Note, step))
                {
                    headX += HEAD_SHIFT * _space;
                }

                var center = new Vector2(headX, GetStepY(step));
                var headColor = !IsPlayable(onset) ? GrayColor : note.WasMissed ? MissColor : InkColor;

                if (step <= -2)
                {
                    // Ledger line below the staff
                    float thickness = 0.12f * _space;
                    DrawRect(center.x - _space, GetStepY(-2) - thickness / 2f, center.x + _space, GetStepY(-2) + thickness / 2f,
                        InkColor);
                }

                if (step >= 10)
                {
                    // Ledger line
                    float thickness = 0.12f * _space;
                    DrawRect(center.x - _space, GetStepY(10) - thickness / 2f, center.x + _space, GetStepY(10) + thickness / 2f,
                        InkColor);
                }

                if (isCymbal)
                {
                    var size = new Vector2(HEAD_HALF_WIDTH * 0.85f, HEAD_HALF_HEIGHT) * _space;
                    DrawLine(center - size, center + size, 0.22f * _space, headColor);
                    DrawLine(center + new Vector2(-size.x, size.y), center + new Vector2(size.x, -size.y), 0.22f * _space,
                        headColor);
                }
                else
                {
                    DrawEllipse(center, HEAD_HALF_WIDTH * _space, HEAD_HALF_HEIGHT * _space, 18f, headColor);
                }

                if (note.IsGhost)
                {
                    DrawParenthesis(center, -1f, headColor);
                    DrawParenthesis(center, 1f, headColor);
                }
                else if (note.IsAccent)
                {
                    float y = GetStepY(-2.2f);
                    DrawLine(new Vector2(x - 0.6f * _space, y + 0.35f * _space), new Vector2(x + 0.6f * _space, y),
                        0.14f * _space, InkColor);
                    DrawLine(new Vector2(x - 0.6f * _space, y - 0.35f * _space), new Vector2(x + 0.6f * _space, y),
                        0.14f * _space, InkColor);
                }

                if (note.IsOpenHiHat)
                {
                    // Open hi-hat: a small circle above the beam
                    float ringY = GetStepY(GetBeamStep(group) + 1.3f);
                    float ringRadius = 0.42f * _space;
                    DrawRing(new Vector2(headX, ringY), ringRadius, 0.12f * _space, headColor);
                }

                if (onset.Dotted)
                {
                    // Dots always go in a space, never on a line
                    float y = GetStepY(step % 2 == 0 ? step + 1 : step);
                    DrawEllipse(new Vector2(headX + 1.05f * _space, y), 0.18f * _space, 0.18f * _space, 0f, InkColor);
                }
            }

            return lowest;
        }

        private void DrawParenthesis(Vector2 center, float side, Color parenthesisColor)
        {
            var top = center + new Vector2(side * 0.85f, 0.6f) * _space;
            var middle = center + new Vector2(side * 1.05f, 0f) * _space;
            var bottom = center + new Vector2(side * 0.85f, -0.6f) * _space;
            DrawLine(top, middle, 0.13f * _space, parenthesisColor);
            DrawLine(middle, bottom, 0.13f * _space, parenthesisColor);
        }

        private bool IsShifted(DrumSheetNote chord, int step)
        {
            bool hasBelow = false;
            bool hasTwoBelow = false;
            foreach (var note in chord.AllNotes)
            {
                int other = GetStaffPosition(note.Pad).Step;
                hasBelow |= other == step - 1;
                hasTwoBelow |= other == step - 2;
            }

            // In a cluster of three, only the middle one moves
            return hasBelow && !hasTwoBelow;
        }

        private int GetBeamStep(DrumSheetLayout.Group group)
        {
            int highest = 0;
            foreach (var onset in group.Onsets)
            {
                foreach (var note in onset.Note.AllNotes)
                {
                    highest = Mathf.Max(highest, GetStaffPosition(note.Pad).Step);
                }
            }

            return Mathf.Max(LOWEST_BEAM_STEP, highest + STEM_STEPS);
        }

        /// <returns>
        /// The position on the staff, where 0 is the bottom line, 1 is the space above it, and so on.
        /// </returns>
        private (int Step, bool IsCymbal) GetStaffPosition(int pad)
        {
            if (_notation == DrumSheetNotation.Elite)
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

            if (_notation == DrumSheetNotation.FiveLane)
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

        #endregion

        #region Shapes

        private void DrawRect(float left, float bottom, float right, float top, Color fill)
        {
            _points.Clear();
            _points.Add(new Vector2(left, bottom));
            _points.Add(new Vector2(right, bottom));
            _points.Add(new Vector2(right, top));
            _points.Add(new Vector2(left, top));
            FillPoints(fill);
        }

        private void DrawLine(Vector2 from, Vector2 to, float thickness, Color fill)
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

        private void DrawRing(Vector2 center, float radius, float thickness, Color fill)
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

        private void DrawEllipse(Vector2 center, float halfWidth, float halfHeight, float degrees, Color fill)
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
