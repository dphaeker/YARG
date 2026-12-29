using System;
using System.Collections;
using System.Collections.Generic;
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

        private IList _measures;

        [SetUp]
        public void SetUp()
        {
            var chart = SongChart.FromDotChart(ParseSettings.Default_Chart, CHART);
            var notes = chart.FourLaneDrums.GetDifficulty(Difficulty.Expert).Notes;
            Assert.That(notes, Has.Count.EqualTo(6));
            _measures = CreateMeasures(chart, notes);
        }

        // Eighth notes on the hi-hat, with a snare after the first one and a kick after the second one
        private const string OFFBEAT_CHART =
            "[Song]\n{\n  Resolution = 480\n}\n" +
            "[SyncTrack]\n{\n  0 = TS 4\n  0 = B 120000\n}\n" +
            "[ExpertDrums]\n{\n  0 = N 2 0\n  0 = N 66 0\n  120 = N 1 0\n  240 = N 2 0\n  240 = N 66 0\n  360 = N 0 0\n}\n";

        [Test]
        public void DrumsBetweenHiHatsDoNotShortenThem()
        {
            var chart = SongChart.FromDotChart(ParseSettings.Default_Chart, OFFBEAT_CHART);
            var measures = CreateMeasures(chart, chart.ProDrums.GetDifficulty(Difficulty.Expert).Notes);
            object group = ((IList) Get(measures[0], "Groups"))[0];

            Assert.That((IList) Get(group, "Chords"), Has.Count.EqualTo(4));
            Assert.That(GetFlags(group, "Upper"), Is.EqualTo(new[] { 1, 1 }));
            Assert.That(GetFlags(group, "Lower"), Is.EqualTo(new[] { 1, 2 }));

            // The drums start a sixteenth late
            Assert.That(Get(group, "HasRest"), Is.False);
            Assert.That(Get(Get(group, "Upper"), "HasRest"), Is.False);
            Assert.That(Get(Get(group, "Lower"), "HasRest"), Is.True);
            Assert.That(Get(Get(group, "Lower"), "RestFlags"), Is.EqualTo(2));
        }

        private static object Get(object target, string field)
        {
            return target.GetType().GetField(field).GetValue(target);
        }

        private static int[] GetFlags(object group, string voice)
        {
            var onsets = (IList) Get(Get(group, voice), "Onsets");
            var flags = new int[onsets.Count];
            for (int i = 0; i < flags.Length; i++)
            {
                flags[i] = (int) Get(onsets[i], "Flags");
            }

            return flags;
        }

        private static IList CreateMeasures(SongChart chart, List<DrumNote> notes)
        {
            var type = Type.GetType("YARG.Gameplay.HUD.DrumSheet.DrumSheetLayout, Assembly-CSharp", true);
            object layout = Activator.CreateInstance(type, chart);
            var notation = Type.GetType("YARG.Gameplay.HUD.DrumSheet.DrumSheetNotation, Assembly-CSharp", true);
            var sheetNotes = type.GetMethod("CreateSheetNotes").Invoke(layout, new object[] { notes });
            type.GetMethod("SetNotes").Invoke(layout, new[] { sheetNotes, Enum.ToObject(notation, 0) });
            return (IList) type.GetProperty("Measures").GetValue(layout);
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
