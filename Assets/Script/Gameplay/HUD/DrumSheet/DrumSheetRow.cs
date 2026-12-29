using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core.Chart;
using YARG.Gameplay.HUD.Sheet;

namespace YARG.Gameplay.HUD.DrumSheet
{
    /// <summary>
    /// Draws one line of drum sheet music.
    /// </summary>
    public class DrumSheetRow : SheetRow
    {
        private const float HEAD_HALF_WIDTH  = 0.62f;
        private const float HEAD_HALF_HEIGHT = 0.46f;
        private const float HEAD_SHIFT       = HEAD_HALF_WIDTH * 2f - 0.1f;

        private const int STEM_STEPS       = 6;
        private const int LOWEST_BEAM_STEP = 13;

        // The same for the drums, which have their stems down
        private const int DOWN_STEM_STEPS   = 6;
        private const int HIGHEST_DOWN_BEAM = -2;

        // Where the rest goes if only one of the voices has one
        private const int REST_STEP       = 4;
        private const int UPPER_REST_STEP = 11;
        private const int LOWER_REST_STEP = 1;

        private const float HIT_RADIUS  = 0.36f;
        private const float HIT_OUTLINE = 0.07f;

        private static readonly Color HitOutlineColor = new(1f, 1f, 1f, 0.9f);

        protected override float RowHeightSpaces   => 14.5f;
        protected override float StaffBottomSpaces => 4f;
        protected override float ClefWidth         => 3f;

        protected override int MeasureTotal => _layout.Measures.Count;

        protected override SheetMeasure GetMeasureTiming(int index) => _layout.Measures[index];

        private DrumSheetLayout.Measure GetMeasure(int i) => _layout.Measures[_firstMeasure + i];

        private DrumSheetLayout _layout;
        private DrumSheetHits _hits;
        private DrumSheetNotation _notation;

        // Ticks of the first and last note that can be played
        private uint _playableStart;
        private uint _playableEnd = uint.MaxValue;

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

        /// <returns>A value that changes whenever a note in this row gets missed, or a hit gets added to it.</returns>
        public override int GetNoteStateHash()
        {
            int hash = 17;
            for (int i = 0; i < _measureCount; i++)
            {
                hash = unchecked(hash * 31 + _hits.GetHits(_firstMeasure + i).Count);
                foreach (var group in GetMeasure(i).Groups)
                {
                    foreach (var chord in group.Chords)
                    {
                        foreach (var note in chord.AllNotes)
                        {
                            hash = unchecked(hash * 31 + (note.WasMissed ? 1 : 0));
                        }
                    }
                }
            }

            return hash;
        }

        #region Text

        protected override void UpdateTexts()
        {
            int used = 0;
            for (int i = 0; i < _measureCount; i++)
            {
                var measure = GetMeasure(i);

                AddMeasureTexts(ref used, i, 14f, 19.6f);

                foreach (var group in measure.Groups)
                {
                    // Once is enough if both voices have triplets
                    bool isUpper = group.Upper.IsTriplet;
                    var voice = isUpper ? group.Upper : group.Lower;
                    if (!voice.IsTriplet)
                    {
                        continue;
                    }

                    float middle = (GetNoteX(i, group.Start) + GetNoteX(i, voice.Onsets[^1].Tick)) / 2f;
                    float step = GetBeamStep(voice, isUpper) + (isUpper ? 1.8f : -1.8f);
                    AddText(ref used, "3", middle + (isUpper ? HEAD_HALF_WIDTH : -HEAD_HALF_WIDTH) * _space, GetStepY(step),
                        1.4f, TextAlignmentOptions.Center, FontStyles.Italic);
                }
            }

            HideUnusedTexts(used);
        }

        #endregion

        #region Drawing

        protected override bool CanDraw => _layout != null && _barX != null && _measureCount > 0;

        protected override void Draw()
        {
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

            DrawBarLines(GetStepY(0), GetStepY(8));
        }

        private void DrawMeasure(int i)
        {
            var measure = GetMeasure(i);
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
                    DrawRest(GetNoteX(i, group.Start), REST_STEP, group.RestFlags, group.RestDotted);
                }

                DrawVoice(i, group, group.Upper, true);
                DrawVoice(i, group, group.Lower, false);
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

        private void DrawVoice(int measureIndex, DrumSheetLayout.Group group, DrumSheetLayout.Voice voice, bool isUpper)
        {
            var onsets = voice.Onsets;
            if (onsets.Count == 0)
            {
                return;
            }

            if (voice.HasRest)
            {
                DrawRest(GetNoteX(measureIndex, group.Start), isUpper ? UPPER_REST_STEP : LOWER_REST_STEP,
                    voice.RestFlags, voice.RestDotted);
            }

            // Stems go up on the right side of the note, or down on the left side
            float direction = isUpper ? 1f : -1f;
            float stemOffset = direction * (HEAD_HALF_WIDTH - 0.07f) * _space;
            float beamY = GetStepY(GetBeamStep(voice, isUpper));
            float stemThickness = 0.14f * _space;
            float beamThickness = 0.5f * _space;
            float beamSpacing = 0.78f * _space;

            for (int i = 0; i < onsets.Count; i++)
            {
                var onset = onsets[i];
                float x = GetNoteX(measureIndex, onset.Tick);
                var stemColor = IsPlayable(onset) ? InkColor : GrayColor;
                float stemX = x + stemOffset;

                float stemStart = GetStepY(DrawHeads(voice, onset, x, isUpper));
                DrawRect(stemX - stemThickness / 2f, Mathf.Min(stemStart, beamY), stemX + stemThickness / 2f,
                    Mathf.Max(stemStart, beamY), stemColor);

                bool hasPrevious = i > 0 && onsets[i - 1].Flags > 0;
                bool hasNext = i + 1 < onsets.Count && onsets[i + 1].Flags > 0;
                float nextStemX = i + 1 < onsets.Count
                    ? GetNoteX(measureIndex, onsets[i + 1].Tick) + stemOffset
                    : 0f;

                for (int level = 0; level < onset.Flags; level++)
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

                    float beamBottom = isUpper ? y - beamThickness : y;
                    if (hasNext && onsets[i + 1].Flags > level)
                    {
                        DrawRect(stemX - stemThickness / 2f, beamBottom, nextStemX + stemThickness / 2f,
                            beamBottom + beamThickness, stemColor);
                    }
                    else if (!hasPrevious || onsets[i - 1].Flags <= level)
                    {
                        // Short beam that only belongs to this note
                        float stub = (hasPrevious ? -1f : 1f) * 0.9f * _space;
                        DrawRect(Mathf.Min(stemX, stemX + stub), beamBottom, Mathf.Max(stemX, stemX + stub),
                            beamBottom + beamThickness, stemColor);
                    }
                }
            }
        }

        /// <returns>The staff step of the note that is furthest from the beam, where the stem starts.</returns>
        private int DrawHeads(DrumSheetLayout.Voice voice, DrumSheetLayout.Onset onset, float x, bool isUpper)
        {
            int stemStep = isUpper ? int.MaxValue : int.MinValue;
            foreach (var note in onset.Notes)
            {
                var (step, isCymbal) = GetStaffPosition(note.Pad);
                stemStep = isUpper ? Mathf.Min(stemStep, step) : Mathf.Max(stemStep, step);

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
                    // Beyond the beam, and beyond the open hi-hat circle
                    float y = GetStepY(GetBeamStep(voice, isUpper) + (isUpper ? 2.7f : -1.2f));
                    DrawLine(new Vector2(x - 0.6f * _space, y + 0.35f * _space), new Vector2(x + 0.6f * _space, y),
                        0.14f * _space, InkColor);
                    DrawLine(new Vector2(x - 0.6f * _space, y - 0.35f * _space), new Vector2(x + 0.6f * _space, y),
                        0.14f * _space, InkColor);
                }

                if (note.IsOpenHiHat)
                {
                    // Open hi-hat: a small circle above the beam
                    float ringY = GetStepY(GetBeamStep(voice, isUpper) + 1.3f);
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

            return stemStep;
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

        private int GetBeamStep(DrumSheetLayout.Voice voice, bool isUpper)
        {
            int highest = 0;
            int lowest = int.MaxValue;
            foreach (var onset in voice.Onsets)
            {
                foreach (var note in onset.Notes)
                {
                    int step = GetStaffPosition(note.Pad).Step;
                    highest = Mathf.Max(highest, step);
                    lowest = Mathf.Min(lowest, step);
                }
            }

            return isUpper
                ? Mathf.Max(LOWEST_BEAM_STEP, highest + STEM_STEPS)
                : Mathf.Min(HIGHEST_DOWN_BEAM, lowest - DOWN_STEM_STEPS);
        }

        private (int Step, bool IsCymbal) GetStaffPosition(int pad)
        {
            return DrumSheetStaff.GetPosition(_notation, pad);
        }

        #endregion
    }
}
