using System;
using System.Collections;
using NUnit.Framework;
using YARG.Core;
using YARG.Core.Chart;

namespace YARG.Tests.EditMode
{
    public class DrumSheetLayoutTests
    {
        private const uint RESOLUTION = 480;

        private const float FIRST_BEAT_X = 100f;
        private const float BAR_LINE_X   = 500f;
        private const float NEXT_BEAT_X  = 540f;

        // The first measure has a note on each beat and one just before the end, and the second is empty.
        private const string CHART =
            "[Song]\n{\n  Resolution = 480\n}\n" +
            "[SyncTrack]\n{\n  0 = TS 4\n  0 = B 120000\n}\n" +
            "[ExpertDrums]\n{\n  0 = N 0 0\n  480 = N 1 0\n  960 = N 0 0\n  1440 = N 1 0\n  1800 = N 1 0\n  3840 = N 0 0\n}\n";

        private object _layout;
        private IList _measures;

        [SetUp]
        public void SetUp()
        {
            var chart = SongChart.FromDotChart(ParseSettings.Default_Chart, CHART);
            var notes = chart.FourLaneDrums.GetDifficulty(Difficulty.Expert).Notes;
            Assert.That(notes, Has.Count.EqualTo(6));

            var type = Type.GetType("YARG.Gameplay.HUD.DrumSheet.DrumSheetLayout, Assembly-CSharp", true);
            _layout = Activator.CreateInstance(type, chart);
            var sheetNotes = type.GetMethod("CreateSheetNotes").Invoke(_layout, new object[] { notes });
            type.GetMethod("SetNotes").Invoke(_layout, new[] { sheetNotes });
            _measures = (IList) type.GetProperty("Measures").GetValue(_layout);
        }

        [TestCase(0u)]
        [TestCase(480u)]
        [TestCase(960u)]
        [TestCase(1440u)]
        [TestCase(1800u)]
        public void CursorLinesUpWithNotes(uint tick)
        {
            float noteX = FIRST_BEAT_X + (BAR_LINE_X - FIRST_BEAT_X) * tick / (4f * RESOLUTION);
            Assert.That(GetCursorX(0, tick), Is.EqualTo(noteX).Within(0.01f));
        }

        [Test]
        public void CursorReachesTheNextMeasure()
        {
            Assert.That(GetCursorX(0, 1920), Is.EqualTo(NEXT_BEAT_X).Within(0.01f));
            Assert.That(GetCursorX(1, 3840), Is.EqualTo(NEXT_BEAT_X).Within(0.01f));
        }

        [Test]
        public void CursorNeverMovesBackwards()
        {
            for (int measure = 0; measure < 2; measure++)
            {
                float last = FIRST_BEAT_X;
                for (uint tick = 0; tick <= 1920; tick += 10)
                {
                    float x = GetCursorX(measure, (uint) measure * 1920 + tick);
                    Assert.That(x, Is.GreaterThanOrEqualTo(last));
                    last = x;
                }
            }
        }

        private float GetCursorX(int index, uint tick)
        {
            var measure = _measures[index];
            return (float) measure.GetType().GetMethod("GetCursorX")
                .Invoke(measure, new object[] { (double) tick, FIRST_BEAT_X, BAR_LINE_X, NEXT_BEAT_X });
        }
    }
}
