using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core.Chart;

namespace YARG.Helpers
{
    /// <summary>
    /// The tempo of a song in beats per minute, as a listener would count it.
    /// </summary>
    /// <remarks>
    /// Charts made from recordings follow the band, so nearly every beat has a slightly different tempo.
    /// </remarks>
    public static class SongTempo
    {
        /// <summary>How far to look back and ahead, in seconds of the song.</summary>
        private const double SPAN = 2;

        /// <summary>
        /// The tempo around the given time, evened out over a few beats.
        /// </summary>
        public static double GetAround(SyncTrack sync, double time)
        {
            double start = Math.Max(0, time - SPAN);
            double end = Math.Max(0, time) + SPAN;
            double beats = (sync.TimeToTick(end) - (double) sync.TimeToTick(start)) / sync.Resolution;
            return beats * 60 / (end - start);
        }

        /// <summary>
        /// The tempo to show around the given time. Stays the same while the tempo is only just off,
        /// so that it doesn't flicker between two numbers.
        /// </summary>
        public static double GetSteady(SyncTrack sync, double time, float speed, double shown)
        {
            double bpm = GetAround(sync, time) * speed;
            return Math.Abs(bpm - shown) < 0.7 ? shown : Math.Round(bpm);
        }

        /// <summary>
        /// The tempo that sits in the middle of the song's tempos, each counted for as long as it lasts.
        /// </summary>
        public static double GetMain(SyncTrack sync, double songEnd)
        {
            var tempos = new List<(double Bpm, double Length)>();
            for (int i = 0; i < sync.Tempos.Count; i++)
            {
                double end = i + 1 < sync.Tempos.Count ? sync.Tempos[i + 1].Time : songEnd;
                tempos.Add((sync.Tempos[i].BeatsPerMinute, Math.Max(0, end - sync.Tempos[i].Time)));
            }

            double half = tempos.Sum(tempo => tempo.Length) / 2;
            foreach (var (bpm, length) in tempos.OrderBy(tempo => tempo.Bpm))
            {
                half -= length;
                if (half <= 0)
                {
                    return bpm;
                }
            }

            return 0;
        }
    }
}
