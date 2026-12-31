using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using DG.Tweening.Core;
using DG.Tweening.Plugins.Options;
using UnityEngine;
using YARG.Core;
using YARG.Core.Audio;
using YARG.Localization;
using YARG.Menu.Persistent;
using YARG.Player;
using YARG.Settings;

namespace YARG.Gameplay
{
    public partial class GameManager
    {
        private const double DEFAULT_VOLUME = 1.0;
        public class StemState
        {
            private SongStem _stem;
            public double Volume => GetVolumeSetting();
            public int Total;
            public int Audible;
            public int ReverbCount;
            public float WhammyPitch;

            public StemState(SongStem stem)
            {
                _stem = stem;
            }

            public double SetMute(bool muted, bool keepAudibleUntilAllMiss)
            {
                if (muted)
                {
                    --Audible;
                }
                else if (Audible < Total)
                {
                    ++Audible;
                }

                if (keepAudibleUntilAllMiss)
                {
                    return Audible > 0 ? Volume : 0;
                }

                return Volume * Audible / Total;
            }

            public bool SetReverb(bool reverb)
            {
                if (reverb)
                {
                    ++ReverbCount;
                }
                else if (ReverbCount > 0)
                {
                    --ReverbCount;
                }
                return ReverbCount > 0;
            }

            public float SetWhammyPitch(float percent)
            {
                // TODO: Would be nice to handle multiple inputs
                // but for now last one wins
                WhammyPitch = Mathf.Clamp01(percent);
                return WhammyPitch;
            }

            private double GetVolumeSetting()
            {
                return _stem switch
                {
                    SongStem.Guitar    => SettingsManager.Settings.GuitarVolume.Value,
                    SongStem.Rhythm    => SettingsManager.Settings.RhythmVolume.Value,
                    SongStem.Bass      => SettingsManager.Settings.BassVolume.Value,
                    SongStem.Keys      => SettingsManager.Settings.KeysVolume.Value,
                    SongStem.Drums1    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Drums2    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Drums3    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Drums4    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Vocals    => SettingsManager.Settings.VocalsVolume.Value,
                    SongStem.Song      => SettingsManager.Settings.SongVolume.Value,
                    SongStem.Crowd     => SettingsManager.Settings.CrowdVolume.Value,
                    SongStem.Sfx       => SettingsManager.Settings.SfxVolume.Value,
                    SongStem.DrumSfx   => SettingsManager.Settings.DrumSfxVolume.Value,
                    SongStem.Metronome => SettingsManager.Settings.MetronomeVolume.Value,
                    _                  => DEFAULT_VOLUME
                };
            }
        }

        private readonly Dictionary<SongStem, StemState>        _stemStates = new();
        private readonly HashSet<SongStem>                      _removedStems = new();
        private          SongStem                               _backgroundStem;
        private          TweenerCore<double, double, NoOptions> _volumeTween;

        private void LoadAudio()
        {
            _stemStates.Clear();
            GlobalVariables.State.SongSpeedChanged = false;
            _mixer = Song.LoadAudio(GlobalVariables.State.SongSpeed, DEFAULT_VOLUME, _censorshipEnabled);
            if (_mixer == null)
            {
                _loadState = LoadFailureState.Error;
                _loadFailureMessage = "Failed to load audio!";
                return;
            }

            _backgroundStem = SongStem.Song;
            foreach (var channel in _mixer.Channels)
            {
                _stemStates.TryAdd(channel.Stem, new StemState(channel.Stem));
            }

            _backgroundStem = _stemStates.Count > 1 ? SongStem.Song : _stemStates.First().Key;
        }

        /// <summary>
        /// Leaves out the recording of the player's instrument, if they chose that.
        /// </summary>
        private void RemoveOriginalSound(YargPlayer player)
        {
            // In a replay and for bots, nobody plays the part out loud
            if (player.Profile.IsBot || IsReplay)
            {
                return;
            }

            var instrument = player.Profile.CurrentInstrument;
            var (setting, name) = OriginalSound.Get(instrument);
            if (setting.Value)
            {
                return;
            }

            var stems = instrument.ToSongStems().ToList();
            bool isRhythm = instrument == Instrument.ProGuitar_17Fret;
            if ((isRhythm || (stems[0] == SongStem.Bass && !_stemStates.ContainsKey(SongStem.Bass))) &&
                _stemStates.ContainsKey(SongStem.Rhythm))
            {
                stems = new List<SongStem> { SongStem.Rhythm };
            }

            bool removed = false;
            foreach (var stem in stems)
            {
                if (stem != _backgroundStem && _stemStates.ContainsKey(stem))
                {
                    // Not the volume setting, because that changes on every miss and in the pause menu
                    GlobalAudioHandler.SetVolumeMultiplier(stem, 0);
                    _removedStems.Add(stem);
                    removed = true;
                }
            }

            if (!removed)
            {
                ToastManager.ToastInformation(Localize.Key("Gameplay.OriginalSound", name));
            }
        }

        private void RestoreOriginalSound(SongStem stem)
        {
            if (_removedStems.Remove(stem))
            {
                GlobalAudioHandler.SetVolumeMultiplier(stem, 1);
            }
        }

        public void ChangeStarPowerStatus(bool active)
        {
            StarPowerActivations += active ? 1 : -1;
            if (StarPowerActivations < 0)
                StarPowerActivations = 0;
        }

        public void ChangeStemMuteState(SongStem stem, bool muted, float duration = 0.0f)
        {
            // The recorded drums keep playing when the drummer stops. Leaving them out is the
            // choice of the player, see RemoveOriginalSound.
            if (stem is SongStem.Drums1 or SongStem.Drums2 or SongStem.Drums3 or SongStem.Drums4)
            {
                return;
            }

            var setting = SettingsManager.Settings.MuteOnMiss.Value;
            if (setting == AudioFxMode.Off
            || !_stemStates.TryGetValue(stem, out var state)
            || (setting == AudioFxMode.MultitrackOnly && stem == _backgroundStem))
            {
                return;
            }

            // The background stem keeps its own split: it stands in for players whose instrument
            // has no stem of its own, so one of them missing should not silence the whole song.
            bool keepAudibleUntilAllMiss = SettingsManager.Settings.MuteOnlyWhenAllPlayersMiss.Value
                && stem != _backgroundStem;

            double volume = state.SetMute(muted, keepAudibleUntilAllMiss);

            if (duration <= 0.0f)
            {
                GlobalAudioHandler.SetVolumeSetting(stem, volume);
                return;
            }

            if (_volumeTween == null || !_volumeTween.IsPlaying())
            {
                _volumeTween = DOTween.To(() => GlobalAudioHandler.GetVolumeSetting(stem),
                    x => GlobalAudioHandler.SetVolumeSetting(stem, x), volume, duration);
            }
            else
            {
                _volumeTween.ChangeEndValue(volume);
            }
        }

        public void ChangeStemReverbState(SongStem stem, bool reverb)
        {
            var setting = SettingsManager.Settings.UseStarpowerFx.Value;
            if (setting == AudioFxMode.Off)
            {
                return;
            }

            StemState state;
            while (!_stemStates.TryGetValue(stem, out state))
            {
                if (stem == _backgroundStem)
                {
                    return;
                }
                stem = _backgroundStem;
            }

            if (setting == AudioFxMode.MultitrackOnly && stem == _backgroundStem)
            {
                return;
            }

            bool reverbActive = state.SetReverb(reverb);
            GlobalAudioHandler.SetReverbSetting(stem, reverbActive);
        }

        public void ChangeStemWhammyPitch(SongStem stem, float percent)
        {
            // If Whammy FX is turned off, ignore.
            if (!SettingsManager.Settings.UseWhammyFx.Value)
            {
                return;
            }

            // If the specified stem is the same as the background stem,
            // ignore the request. This may be a chart without separate
            // stems for each instrument. In that scenario we don't want
            // to pitch bend because we'd be bending the entire track.
            if (stem == _backgroundStem)
            {
                return;
            }

            // If we can't get the state for the stem, bail.
            if (!_stemStates.TryGetValue(stem, out var state))
            {
                return;
            }

            // Set the pitch
            float percentActive = state.SetWhammyPitch(percent);
            GlobalAudioHandler.SetWhammyPitchSetting(stem, percentActive);
        }
    }
}
