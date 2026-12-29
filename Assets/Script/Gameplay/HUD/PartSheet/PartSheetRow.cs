using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using YARG.Core.Chart;
using YARG.Gameplay.HUD.Sheet;

namespace YARG.Gameplay.HUD.PartSheet
{
    /// <summary>
    /// Draws one line of tab or notes for guitar, bass or vocals.
    /// </summary>
    public class PartSheetRow : SheetRow
    {
        private const float HEAD_HALF_WIDTH  = 0.62f;
        private const float HEAD_HALF_HEIGHT = 0.46f;
        private const float HEAD_SHIFT       = HEAD_HALF_WIDTH * 2f - 0.1f;

        private const float STEM_STEPS = 6.5f;

        // Distance between two strings, in staff steps (so half of this in staff spaces)
        private const float STRING_STEPS = 2.7f;

        // The same distances as on a staff, for the stems below the tab
        private const float TAB_STEM_TOP    = -1.6f;
        private const float TAB_STEM_BOTTOM = -6f;

        private const float LYRIC_SIZE = 1.9f;

        private static readonly Color HitColor     = new(0.05f, 0.52f, 0.22f);
        private static readonly Color HeldColor    = new(0.10f, 0.10f, 0.12f, 0.28f);
        private static readonly Color TabLineColor = new(0.50f, 0.50f, 0.52f);
        private static readonly Color PaperColor   = new(0.97f, 0.96f, 0.92f);

        // Relative to the line that the clef marks (G or F), in staff spaces
        private static readonly Vector2[] TrebleClef =
        {
            new(0.10f, -0.42f), new(-0.38f, -0.10f), new(-0.30f, 0.52f), new(0.25f, 0.78f), new(0.85f, 0.45f),
            new(0.98f, -0.25f), new(0.55f, -0.88f), new(-0.20f, -1.00f), new(-0.92f, -0.62f), new(-1.15f, 0.20f),
            new(-0.80f, 1.15f), new(-0.10f, 2.00f), new(0.42f, 2.85f), new(0.48f, 3.75f), new(0.22f, 4.30f),
            new(-0.10f, 3.95f), new(-0.22f, 3.10f), new(-0.02f, 1.60f), new(0.20f, 0.00f), new(0.42f, -1.60f),
            new(0.32f, -2.35f), new(-0.10f, -2.62f), new(-0.48f, -2.35f)
        };

        private static readonly Vector2[] BassClef =
        {
            new(-0.75f, 0.05f), new(-0.62f, 0.62f), new(0.00f, 0.95f), new(0.65f, 0.60f), new(0.80f, -0.15f),
            new(0.42f, -1.25f), new(-0.30f, -2.05f), new(-1.00f, -2.55f)
        };

        // Where the sharps and flats of the key signature go on a treble staff
        private static readonly int[] SharpSteps = { 8, 5, 9, 6, 3, 7, 4 };
        private static readonly int[] FlatSteps  = { 4, 7, 3, 6, 2, 5, 1 };

        private PartSheetLayout _layout;
        private PartSheetNotation _notation;
        private int _stringCount;
        private bool _hasLyrics;

        // Ticks of the first and last note that can be played
        private uint _playableStart;
        private uint _playableEnd = uint.MaxValue;

        // The fret numbers, which change color when they're played
        private readonly List<(TextMeshProUGUI Text, PartSheetEvent Event)> _fretTexts = new();

        private bool IsTab => _notation == PartSheetNotation.Tab;

        private float TopStep => IsTab ? (_stringCount - 1) * STRING_STEPS : 8f;

        // Room above the staff for high notes, or above the tab for bends and hammer-ons
        private float HighestStep => IsTab ? TopStep + 4f : Mathf.Max(12f, _layout.HighestStep + 3f);

        protected override float StaffBottomSpaces => IsTab
            ? -TAB_STEM_BOTTOM / 2f + 0.6f
            : Mathf.Max(2.5f, -_layout.LowestStep / 2f + 1.2f) + (_hasLyrics ? LYRIC_SIZE + 0.4f : 0f);

        // The measure numbers and sections are above everything else
        protected override float RowHeightSpaces => StaffBottomSpaces + HighestStep / 2f + 2.9f;

        protected override float ClefWidth => IsTab ? 2.6f : 3.6f + Mathf.Abs(_layout.Key) * 0.85f;

        protected override int MeasureTotal => _layout.Measures.Count;

        protected override SheetMeasure GetMeasureTiming(int index) => _layout.Measures[index];

        private PartSheetLayout.Measure GetMeasure(int i) => _layout.Measures[_firstMeasure + i];

        public void Initialize(PartSheetLayout layout, PartSheetNotation notation, int stringCount, bool hasLyrics)
        {
            _layout = layout;
            _notation = notation;
            _stringCount = stringCount;
            _hasLyrics = hasLyrics;
        }

        public void SetPlayableRange(uint start, uint end)
        {
            _playableStart = start;
            _playableEnd = end;
            OnNoteStatesChanged();
        }

        /// <returns>The height of a pitch on the staff, relative to this row's pivot.</returns>
        public float GetPitchY(float pitch)
        {
            return GetStepY(Mathf.Clamp(_layout.GetStep(pitch), _layout.LowestStep - 2, _layout.HighestStep + 2));
        }

        /// <summary>The size of a note head.</summary>
        public float HeadSize => HEAD_HALF_WIDTH * 2f * _space;

        public override int GetNoteStateHash()
        {
            int hash = 17;
            for (int i = 0; i < _measureCount; i++)
            {
                foreach (var group in GetMeasure(i).Groups)
                {
                    foreach (var sheetEvent in group.Events)
                    {
                        hash = unchecked(hash * 31 + (int) sheetEvent.State);
                    }
                }
            }

            return hash;
        }

        public override void OnNoteStatesChanged()
        {
            foreach (var (text, sheetEvent) in _fretTexts)
            {
                text.color = GetColor(sheetEvent);
            }

            base.OnNoteStatesChanged();
        }

        private Color GetColor(PartSheetEvent sheetEvent)
        {
            if (sheetEvent.Tick < _playableStart || sheetEvent.Tick > _playableEnd)
            {
                return GrayColor;
            }

            return sheetEvent.State switch
            {
                PartSheetNoteState.Hit    => HitColor,
                PartSheetNoteState.Missed => MissColor,
                _                         => InkColor
            };
        }

        private float GetNoteStep(PartSheetNote note) => IsTab ? note.String * STRING_STEPS : note.Step;

        #region Text

        protected override void UpdateTexts()
        {
            int used = 0;
            _fretTexts.Clear();
            float left = rectTransform.rect.xMin;
            if (IsTab)
            {
                for (int i = 0; i < 3; i++)
                {
                    float step = TopStep / 2f + (1 - i) * TopStep * 0.3f;
                    AddText(ref used, "TAB"[i].ToString(), left + 1.4f * _space, GetStepY(step), TopStep * 0.17f + 0.3f,
                        TextAlignmentOptions.Center, FontStyles.Bold);
                }
            }
            else if (_layout.Clef != PartSheetClef.Treble)
            {
                // Sounds an octave lower than written
                float step = _layout.Clef == PartSheetClef.BassOctaveDown ? -1.6f : -4.4f;
                AddText(ref used, "8", left + 1.6f * _space, GetStepY(step), 1.3f, TextAlignmentOptions.Center,
                    FontStyles.Normal);
            }

            float lyricEnd = float.NegativeInfinity;
            for (int i = 0; i < _measureCount; i++)
            {
                AddMeasureTexts(ref used, i, HighestStep + 1.2f, HighestStep + 3.8f, TopStep / 2f);
                foreach (var group in GetMeasure(i).Groups)
                {
                    foreach (var sheetEvent in group.Events)
                    {
                        AddEventTexts(ref used, i, sheetEvent, ref lyricEnd);
                    }

                    if (group.IsTriplet && group.Events.Count > 0)
                    {
                        float middle = (GetNoteX(i, group.Start) + GetNoteX(i, group.Events[^1].Tick)) / 2f;
                        bool isUp = IsStemUp(group);
                        float step = GetBeamStep(group, isUp) + (isUp ? 1.8f : 1.5f);
                        AddText(ref used, "3", middle, GetStepY(step), 1.4f, TextAlignmentOptions.Center,
                            FontStyles.Italic);
                    }
                }
            }

            HideUnusedTexts(used);
        }

        private void AddEventTexts(ref int used, int i, PartSheetEvent sheetEvent, ref float lyricEnd)
        {
            float x = GetNoteX(i, sheetEvent.Tick);
            foreach (var note in sheetEvent.Notes)
            {
                var source = note.Source;
                if (IsTab)
                {
                    string fret = source.IsMuted ? "x" : note.Fret.ToString();
                    if (source.IsHarmonic || source.IsPinchHarmonic)
                    {
                        fret = $"<{fret}>";
                    }

                    var text = AddText(ref used, fret, x, GetStepY(GetNoteStep(note)), 1.75f, TextAlignmentOptions.Center,
                        FontStyles.Bold);
                    _fretTexts.Add((text, sheetEvent));

                    if (note.SlidePitch >= 0 && !IsSlideTargetWritten(sheetEvent, note) && TryGetSlideEnd(i, note, out float slideX))
                    {
                        var target = AddText(ref used, source.SlideToFret.ToString(), slideX, GetStepY(GetNoteStep(note)), 1.45f,
                            TextAlignmentOptions.Center, FontStyles.Bold);
                        _fretTexts.Add((target, sheetEvent));
                    }
                }

                if (source is { IsBend: true })
                {
                    AddText(ref used, GetBendName(source.BendSteps), x + 1.5f * _space, GetBendTop(note) + 0.75f * _space, 1.2f,
                        TextAlignmentOptions.Center, FontStyles.Normal);
                }
            }

            string technique = GetTechniqueName(sheetEvent.Notes[0].Source?.ParentOrSelf);
            if (technique != null)
            {
                AddText(ref used, technique, x, GetTechniqueY(sheetEvent), 1.25f, TextAlignmentOptions.Center, FontStyles.Bold);
            }

            if (!string.IsNullOrEmpty(sheetEvent.Lyric))
            {
                float size = LYRIC_SIZE * _space;
                var lyric = AddText(ref used, sheetEvent.Lyric, x, rectTransform.rect.yMin + (LYRIC_SIZE / 2f + 0.2f) * _space,
                    LYRIC_SIZE, TextAlignmentOptions.Left, FontStyles.Normal);
                float width = lyric.GetPreferredValues(sheetEvent.Lyric).x;

                // Centered under the note, but never on top of the syllable before it
                float start = Mathf.Max(x - width / 2f, lyricEnd + size * 0.12f);
                lyric.rectTransform.anchoredPosition = new Vector2(start, lyric.rectTransform.anchoredPosition.y);
                lyricEnd = start + width;
            }
        }

        private static string GetTechniqueName(ProGuitarNote note)
        {
            if (note == null)
            {
                return null;
            }

            if (note.IsTap)
            {
                return "T";
            }

            if (note.IsHopo)
            {
                return note.IsPullOff ? "P" : "H";
            }

            return note.IsPalmMuted ? "PM" : null;
        }

        private static string GetBendName(float steps)
        {
            int quarters = Mathf.Max(1, Mathf.RoundToInt(steps * 4f));
            string fraction = (quarters % 4) switch
            {
                1 => "1/4",
                2 => "1/2",
                3 => "3/4",
                _ => ""
            };

            return quarters == 4 ? "full" : quarters < 4 ? fraction : $"{quarters / 4} {fraction}".Trim();
        }

        private float GetTechniqueY(PartSheetEvent sheetEvent)
        {
            float highest = sheetEvent.Notes.Max(GetNoteStep);
            return GetStepY(IsTab ? TopStep + 1.8f : Mathf.Max(highest, 8f) + 2.6f);
        }

        private float GetBendTop(PartSheetNote note)
        {
            return GetStepY(IsTab ? TopStep + 1.8f : Mathf.Max(note.Step + 3f, 9.5f));
        }

        #endregion

        #region Drawing

        protected override bool CanDraw => _layout != null && _barX != null && _measureCount > 0;

        protected override void Draw()
        {
            DrawStaff();
            DrawHeldFromPreviousRow();
            for (int i = 0; i < _measureCount; i++)
            {
                DrawMeasure(i);
            }
        }

        private void DrawStaff()
        {
            float left = rectTransform.rect.xMin;
            float right = _barX[^1];
            float thickness = (IsTab ? 0.08f : 0.11f) * _space;
            int lines = IsTab ? _stringCount : 5;
            for (int line = 0; line < lines; line++)
            {
                float y = GetStepY(line * (IsTab ? STRING_STEPS : 2f));
                DrawRect(left, y - thickness / 2f, right, y + thickness / 2f, IsTab ? TabLineColor : InkColor);
            }

            DrawBarLines(GetStepY(0), GetStepY(TopStep));
            if (!IsTab)
            {
                DrawClef(left + 1.6f * _space);
                DrawKey(left + 3.5f * _space);
            }
        }

        private void DrawClef(float x)
        {
            if (_layout.Clef == PartSheetClef.BassOctaveDown)
            {
                var line = new Vector2(x, GetStepY(6));
                DrawCurve(line, BassClef, 0.26f);
                DrawEllipse(line + BassClef[0] * _space, 0.3f * _space, 0.3f * _space, 0f, InkColor);
                DrawEllipse(line + new Vector2(1.3f, 0.5f) * _space, 0.17f * _space, 0.17f * _space, 0f, InkColor);
                DrawEllipse(line + new Vector2(1.3f, -0.5f) * _space, 0.17f * _space, 0.17f * _space, 0f, InkColor);
            }
            else
            {
                var line = new Vector2(x, GetStepY(2));
                DrawCurve(line, TrebleClef, 0.22f);
                DrawEllipse(line + new Vector2(-0.38f, -2.2f) * _space, 0.28f * _space, 0.28f * _space, 0f, InkColor);
            }
        }

        /// <summary>Draws a smooth line through all of the points.</summary>
        private void DrawCurve(Vector2 origin, Vector2[] points, float thickness)
        {
            const int PIECES = 6;
            var previous = points[0];
            for (int i = 0; i + 1 < points.Length; i++)
            {
                var before = points[Mathf.Max(0, i - 1)];
                var from = points[i];
                var to = points[i + 1];
                var after = points[Mathf.Min(points.Length - 1, i + 2)];
                for (int piece = 1; piece <= PIECES; piece++)
                {
                    float t = piece / (float) PIECES;
                    var point = 0.5f * (2f * from + (to - before) * t + (2f * before - 5f * from + 4f * to - after) * (t * t) +
                        (3f * from - before - 3f * to + after) * (t * t * t));
                    DrawLine(origin + previous * _space, origin + point * _space, thickness * _space, InkColor);
                    DrawEllipse(origin + point * _space, thickness * 0.5f * _space, thickness * 0.5f * _space, 0f, InkColor);
                    previous = point;
                }
            }
        }

        private void DrawKey(float x)
        {
            var steps = _layout.Key >= 0 ? SharpSteps : FlatSteps;
            var accidental = _layout.Key >= 0 ? PartSheetAccidental.Sharp : PartSheetAccidental.Flat;
            int offset = _layout.Clef == PartSheetClef.BassOctaveDown ? -2 : 0;
            for (int i = 0; i < Mathf.Abs(_layout.Key); i++)
            {
                DrawAccidental(new Vector2(x + i * 0.85f * _space, GetStepY(steps[i] + offset)), accidental, InkColor);
            }
        }

        private void DrawAccidental(Vector2 center, PartSheetAccidental accidental, Color fill)
        {
            void Line(float x1, float y1, float x2, float y2, float thickness)
            {
                DrawLine(center + new Vector2(x1, y1) * _space, center + new Vector2(x2, y2) * _space, thickness * _space, fill);
            }

            switch (accidental)
            {
                case PartSheetAccidental.Sharp:
                    Line(-0.16f, -1.15f, -0.16f, 1.0f, 0.1f);
                    Line(0.16f, -1.0f, 0.16f, 1.15f, 0.1f);
                    Line(-0.4f, -0.48f, 0.4f, -0.24f, 0.24f);
                    Line(-0.4f, 0.24f, 0.4f, 0.48f, 0.24f);
                    break;
                case PartSheetAccidental.Flat:
                    Line(-0.28f, -0.6f, -0.28f, 1.5f, 0.11f);
                    Line(-0.28f, 0.3f, 0.12f, 0.45f, 0.18f);
                    Line(0.12f, 0.45f, 0.28f, 0.15f, 0.2f);
                    Line(0.28f, 0.15f, -0.28f, -0.55f, 0.16f);
                    break;
                case PartSheetAccidental.Natural:
                    Line(-0.22f, -0.6f, -0.22f, 1.25f, 0.1f);
                    Line(0.22f, -1.25f, 0.22f, 0.6f, 0.1f);
                    Line(-0.22f, -0.55f, 0.22f, -0.35f, 0.22f);
                    Line(-0.22f, 0.35f, 0.22f, 0.55f, 0.22f);
                    break;
            }
        }

        private void DrawMeasure(int i)
        {
            var measure = GetMeasure(i);
            float middleStep = TopStep / 2f;
            if (measure.IsEmpty)
            {
                // Whole measure rest, which hangs from a line
                float middle = (_beatX[i] + _barX[i + 1]) / 2f;
                float y = GetStepY(IsTab ? middleStep : 5f);
                DrawRect(middle - 0.7f * _space, y, middle + 0.7f * _space, y + 0.5f * _space, InkColor);
                return;
            }

            foreach (var group in measure.Groups)
            {
                if (group.HasRest)
                {
                    DrawRest(GetNoteX(i, group.Start), Mathf.RoundToInt(middleStep), group.RestFlags, group.RestDotted);
                }

                if (group.Events.Count == 0)
                {
                    continue;
                }

                DrawStems(i, group);
                foreach (var sheetEvent in group.Events)
                {
                    DrawEvent(i, sheetEvent);
                }
            }
        }

        private void DrawEvent(int i, PartSheetEvent sheetEvent)
        {
            float x = GetNoteX(i, sheetEvent.Tick);
            var fill = GetColor(sheetEvent);
            foreach (var note in sheetEvent.Notes)
            {
                float y = GetStepY(GetNoteStep(note));
                DrawHeldLine(i, sheetEvent, x, y);
                if (IsTab)
                {
                    // Keeps the string from crossing out the number
                    float halfWidth = (note.Fret >= 10 && !note.Source.IsMuted ? 1.05f : 0.6f) * _space;
                    DrawRect(x - halfWidth, y - 0.7f * _space, x + halfWidth, y + 0.7f * _space, PaperColor);
                }
                else
                {
                    DrawHead(sheetEvent, note, x, fill);
                }

                DrawSlide(i, note, x, y, fill);
                if (note.Source is { IsBend: true })
                {
                    DrawBend(note, x, y, fill);
                }

                if (note.Source is { IsVibrato: true })
                {
                    DrawVibrato(x, GetBendTop(note), fill);
                }
            }

            var source = sheetEvent.Notes[0].Source?.ParentOrSelf;
            if (sheetEvent.ContinuesPrevious || source is { IsHopo: true })
            {
                DrawSlur(i, sheetEvent, x, fill);
            }
        }

        /// <summary>Keeps showing notes that started in the row before this one.</summary>
        private void DrawHeldFromPreviousRow()
        {
            uint start = GetMeasure(0).Start;
            int index = _layout.Events.FindIndex(sheetEvent => sheetEvent.Tick >= start);
            index = index < 0 ? _layout.Events.Count : index;
            if (index == 0 || _layout.Events[index - 1].TickEnd <= start)
            {
                return;
            }

            var held = _layout.Events[index - 1];
            foreach (var note in held.Notes)
            {
                DrawHeldLines(0, held, GetStepY(GetNoteStep(note)));
            }
        }

        private void DrawHeldLines(int first, PartSheetEvent sheetEvent, float y)
        {
            float half = (_hasLyrics ? 0.2f : 0.1f) * _space;
            for (int i = first; i < _measureCount && GetMeasure(i).Start < sheetEvent.TickEnd; i++)
            {
                DrawRect(_barX[i], y - half,
                    GetNoteX(i, Math.Min(sheetEvent.TickEnd, GetMeasure(i).End)), y + half, HeldColor);
            }
        }

        /// <summary>Shows how long to hold a note, if that's longer than it's written.</summary>
        private void DrawHeldLine(int i, PartSheetEvent sheetEvent, float x, float y)
        {
            uint threshold = _hasLyrics ? 0 : sheetEvent.WrittenEnd;
            if (sheetEvent.TickEnd <= Math.Max(threshold, sheetEvent.Tick))
            {
                return;
            }

            float end = GetNoteX(i, Math.Min(sheetEvent.TickEnd, GetMeasure(i).End));
            float start = x + HEAD_HALF_WIDTH * _space;
            if (end > start)
            {
                float half = (_hasLyrics ? 0.2f : 0.1f) * _space;
                DrawRect(start, y - half, end, y + half, HeldColor);
            }

            // The rest of it is in the next measure
            DrawHeldLines(i + 1, sheetEvent, y);
        }

        private void DrawHead(PartSheetEvent sheetEvent, PartSheetNote note, float x, Color fill)
        {
            float headX = x + (note.IsShifted ? HEAD_SHIFT * _space : 0f);
            var center = new Vector2(headX, GetStepY(note.Step));

            // Ledger lines
            float thickness = 0.12f * _space;
            for (int step = -2; step >= note.Step; step -= 2)
            {
                DrawRect(headX - _space, GetStepY(step) - thickness / 2f, headX + _space, GetStepY(step) + thickness / 2f, InkColor);
            }

            for (int step = 10; step <= note.Step; step += 2)
            {
                DrawRect(headX - _space, GetStepY(step) - thickness / 2f, headX + _space, GetStepY(step) + thickness / 2f, InkColor);
            }

            if (note.Pitch < 0 || note.Source is { IsMuted: true })
            {
                // Spoken, or a muted string
                var size = new Vector2(HEAD_HALF_WIDTH * 0.85f, HEAD_HALF_HEIGHT) * _space;
                DrawLine(center - size, center + size, 0.22f * _space, fill);
                DrawLine(center + new Vector2(-size.x, size.y), center + new Vector2(size.x, -size.y), 0.22f * _space, fill);
            }
            else
            {
                DrawEllipse(center, HEAD_HALF_WIDTH * _space, HEAD_HALF_HEIGHT * _space, 18f, fill);
                if (sheetEvent.LongLength > 0)
                {
                    // Half and whole notes are open
                    DrawEllipse(center, HEAD_HALF_WIDTH * 0.72f * _space, HEAD_HALF_HEIGHT * 0.52f * _space, 30f, PaperColor);
                }
            }

            if (note.Accidental != PartSheetAccidental.None)
            {
                float offset = (1.25f + note.AccidentalColumn * 0.9f) * _space;
                DrawAccidental(new Vector2(x - offset, center.y), note.Accidental, fill);
            }

            if (sheetEvent.Dotted)
            {
                // Dots always go in a space, never on a line
                float y = GetStepY(note.Step % 2 == 0 ? note.Step + 1 : note.Step);
                DrawEllipse(new Vector2(headX + 1.05f * _space, y), 0.18f * _space, 0.18f * _space, 0f, InkColor);
            }
        }

        #endregion

        #region Stems and beams

        private bool IsStemUp(PartSheetGroup group)
        {
            if (IsTab)
            {
                return false;
            }

            // Away from the note that is furthest from the middle line
            float highest = group.Events.Max(sheetEvent => sheetEvent.Notes.Max(note => note.Step));
            float lowest = group.Events.Min(sheetEvent => sheetEvent.Notes.Min(note => note.Step));
            return highest + lowest < 8f;
        }

        private float GetBeamStep(PartSheetGroup group, bool isUp)
        {
            if (IsTab)
            {
                return TAB_STEM_BOTTOM;
            }

            return isUp
                ? Mathf.Max(5f, group.Events.Max(sheetEvent => sheetEvent.Notes.Max(note => note.Step)) + STEM_STEPS)
                : Mathf.Min(3f, group.Events.Min(sheetEvent => sheetEvent.Notes.Min(note => note.Step)) - STEM_STEPS);
        }

        private void DrawStems(int i, PartSheetGroup group)
        {
            bool isUp = IsStemUp(group);
            float direction = isUp ? 1f : -1f;
            float stemOffset = IsTab ? 0f : direction * (HEAD_HALF_WIDTH - 0.07f) * _space;
            float beamY = GetStepY(GetBeamStep(group, isUp));
            float stemThickness = 0.14f * _space;
            float beamThickness = 0.45f * _space;
            float beamSpacing = 0.72f * _space;
            var events = group.Events;

            for (int e = 0; e < events.Count; e++)
            {
                var sheetEvent = events[e];
                float stemX = GetNoteX(i, sheetEvent.Tick) + stemOffset;
                var stemColor = sheetEvent.Tick < _playableStart || sheetEvent.Tick > _playableEnd ? GrayColor : InkColor;
                if (sheetEvent.LongLength == 4)
                {
                    // Whole notes don't have a stem
                    continue;
                }

                float stemStart = GetStepY(IsTab ? TAB_STEM_TOP
                    : isUp ? sheetEvent.Notes.Min(note => note.Step) : sheetEvent.Notes.Max(note => note.Step));
                float stemEnd = beamY;
                if (IsTab && sheetEvent.LongLength > 0)
                {
                    // Half notes have a short stem, because a number can't be open
                    stemEnd = GetStepY((TAB_STEM_TOP + TAB_STEM_BOTTOM) / 2f - 0.8f);
                }

                DrawRect(stemX - stemThickness / 2f, Mathf.Min(stemStart, stemEnd), stemX + stemThickness / 2f,
                    Mathf.Max(stemStart, stemEnd), stemColor);
                if (IsTab && sheetEvent.Dotted)
                {
                    DrawEllipse(new Vector2(stemX + 0.5f * _space, stemEnd + 0.9f * _space), 0.16f * _space, 0.16f * _space, 0f,
                        stemColor);
                }

                bool hasPrevious = e > 0 && events[e - 1].Flags > 0;
                bool hasNext = e + 1 < events.Count && events[e + 1].Flags > 0;
                float nextStemX = e + 1 < events.Count ? GetNoteX(i, events[e + 1].Tick) + stemOffset : 0f;
                for (int level = 0; level < sheetEvent.Flags; level++)
                {
                    // The other beams are between the first one and the notes
                    float y = beamY - direction * level * beamSpacing;
                    if (!hasPrevious && !hasNext)
                    {
                        // Nothing to connect to, so draw a flag
                        DrawLine(new Vector2(stemX, y - direction * 0.1f * _space),
                            new Vector2(stemX + 0.8f * _space, y - direction * 1.1f * _space), 0.3f * _space, stemColor);
                        continue;
                    }

                    float beamBottom = isUp ? y - beamThickness : y;
                    if (hasNext && events[e + 1].Flags > level)
                    {
                        DrawRect(stemX - stemThickness / 2f, beamBottom, nextStemX + stemThickness / 2f,
                            beamBottom + beamThickness, stemColor);
                    }
                    else if (!hasPrevious || events[e - 1].Flags <= level)
                    {
                        // Short beam that only belongs to this note
                        float stub = (hasPrevious ? -1f : 1f) * 0.8f * _space;
                        DrawRect(Mathf.Min(stemX, stemX + stub), beamBottom, Mathf.Max(stemX, stemX + stub),
                            beamBottom + beamThickness, stemColor);
                    }
                }
            }
        }

        #endregion

        #region Techniques

        /// <returns>Whether the slide lands far enough from the note to show where.</returns>
        private bool TryGetSlideEnd(int i, PartSheetNote note, out float x)
        {
            x = GetNoteX(i, Math.Min(note.SlideTick, GetMeasure(i).End));
            return x - GetNoteX(i, note.Source?.Tick ?? note.SlideTick) > 2.2f * _space;
        }

        /// <returns>Whether the slide lands on a note that is written anyway.</returns>
        private bool IsSlideTargetWritten(PartSheetEvent sheetEvent, PartSheetNote note)
        {
            int index = _layout.Events.BinarySearch(sheetEvent, EventComparer.Instance) + 1;
            return index > 0 && index < _layout.Events.Count &&
                Math.Abs((long) _layout.Events[index].Tick - note.SlideTick) < 120 &&
                _layout.Events[index].Notes.Exists(other => other.String == note.String && other.Fret == note.Source.SlideToFret);
        }

        private void DrawSlide(int i, PartSheetNote note, float x, float y, Color fill)
        {
            if (note.SlidePitch < 0)
            {
                return;
            }

            bool hasRoom = TryGetSlideEnd(i, note, out float endX);
            endX = hasRoom ? endX : x + 2.4f * _space;
            float slant = Mathf.Sign(note.SlidePitch - note.Pitch) * 0.45f * _space;
            float endY = IsTab ? y : GetStepY(note.SlideStep);
            if (IsTab)
            {
                float halfWidth = (note.Source.SlideToFret >= 10 ? 0.9f : 0.55f) * _space;
                if (hasRoom)
                {
                    DrawRect(endX - halfWidth, y - 0.6f * _space, endX + halfWidth, y + 0.6f * _space, PaperColor);
                }

                DrawLine(new Vector2(x + 1f * _space, y - slant), new Vector2(endX - halfWidth - 0.15f * _space, y + slant),
                    0.14f * _space, fill);
                return;
            }

            DrawLine(new Vector2(x + 0.9f * _space, y), new Vector2(endX - 0.6f * _space, endY), 0.14f * _space, fill);
            DrawEllipse(new Vector2(endX, endY), HEAD_HALF_WIDTH * 0.7f * _space, HEAD_HALF_HEIGHT * 0.7f * _space, 18f, fill);
        }

        private void DrawBend(PartSheetNote note, float x, float y, Color fill)
        {
            // Curves to the right and up, with an arrow at the end
            float top = GetBendTop(note);
            float right = x + 1.5f * _space;
            var from = new Vector2(x + 0.75f * _space, y);
            var corner = new Vector2(right, y);
            var to = new Vector2(right, top);
            var previous = from;
            for (int piece = 1; piece <= 8; piece++)
            {
                float t = piece / 8f;
                var point = Vector2.Lerp(Vector2.Lerp(from, corner, t), Vector2.Lerp(corner, to, t), t);
                DrawLine(previous, point, 0.13f * _space, fill);
                previous = point;
            }

            DrawLine(to + new Vector2(-0.32f, -0.5f) * _space, to, 0.13f * _space, fill);
            DrawLine(to + new Vector2(0.32f, -0.5f) * _space, to, 0.13f * _space, fill);
        }

        private void DrawVibrato(float x, float y, Color fill)
        {
            for (int i = 0; i < 6; i++)
            {
                float side = i % 2 == 0 ? 0.18f : -0.18f;
                DrawLine(new Vector2(x + i * 0.4f * _space, y - side * _space),
                    new Vector2(x + (i + 1) * 0.4f * _space, y + side * _space), 0.13f * _space, fill);
            }
        }

        /// <summary>Connects a note to the one before it, if that's in the same row.</summary>
        private void DrawSlur(int i, PartSheetEvent sheetEvent, float x, Color fill)
        {
            int index = _layout.Events.BinarySearch(sheetEvent, EventComparer.Instance);
            if (index <= 0)
            {
                return;
            }

            var before = _layout.Events[index - 1];
            if (sheetEvent.Tick > before.TickEnd + (sheetEvent.Tick - before.Tick) / 2)
            {
                // Too far apart to be connected
                return;
            }

            int measure = _layout.FindMeasure(before.Tick) - _firstMeasure;
            if (measure < 0 || measure > i)
            {
                return;
            }

            float fromX = GetNoteX(measure, before.Tick);
            float fromY = GetStepY(before.Notes.Max(GetNoteStep)) + 0.85f * _space;
            float toY = GetStepY(sheetEvent.Notes.Max(GetNoteStep)) + 0.85f * _space;
            float height = 0.8f * _space;
            var previous = new Vector2(fromX, fromY);
            for (int piece = 1; piece <= 8; piece++)
            {
                float t = piece / 8f;
                var point = new Vector2(Mathf.Lerp(fromX, x, t), Mathf.Lerp(fromY, toY, t) + 4f * t * (1f - t) * height);
                DrawLine(previous, point, 0.12f * _space, fill);
                previous = point;
            }
        }

        private class EventComparer : IComparer<PartSheetEvent>
        {
            public static readonly EventComparer Instance = new();

            public int Compare(PartSheetEvent x, PartSheetEvent y) => x!.Tick.CompareTo(y!.Tick);
        }

        #endregion
    }
}
