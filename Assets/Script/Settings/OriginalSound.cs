using System.Linq;
using YARG.Core;
using YARG.Core.Audio;
using YARG.Settings.Types;

namespace YARG.Settings
{
    /// <summary>
    /// The choice to hear the recording of an instrument while playing it, or to leave it out.
    /// </summary>
    public static class OriginalSound
    {
        /// <returns>The instrument's setting, and its name in the language file.</returns>
        public static (ToggleSetting Setting, string Name) Get(Instrument instrument)
        {
            var settings = SettingsManager.Settings;
            if (instrument == Instrument.EliteDrums)
            {
                return (settings.OriginalDrums, nameof(settings.OriginalDrums));
            }

            return instrument.ToSongStems().First() switch
            {
                SongStem.Vocals => (settings.OriginalVocals, nameof(settings.OriginalVocals)),
                SongStem.Bass   => (settings.OriginalBass, nameof(settings.OriginalBass)),
                SongStem.Keys   => (settings.OriginalKeys, nameof(settings.OriginalKeys)),
                SongStem.Drums1 => (settings.OriginalDrums, nameof(settings.OriginalDrums)),
                _               => (settings.OriginalGuitar, nameof(settings.OriginalGuitar))
            };
        }
    }
}
