using System;
using System.Collections.Generic;
using System.Globalization;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core.Logging;
using YARG.Core.Song;
using YARG.Core.Utility;
using YARG.Helpers;
using YARG.Localization;
using YARG.Menu.MusicLibrary;
using YARG.Menu.Overshell;
using YARG.Playlists;
using YARG.Song;

namespace YARG.Menu.DifficultySelect
{
    public class DifficultySelectMenu : MonoBehaviour
    {
        private const float MIN_SPEED_PERCENT = 10f;
        private const float MAX_SPEED_PERCENT = 5000f;
        private const float DEFAULT_SPEED_PERCENT = 100f;

        /// <summary>
        /// The saved song speed value
        /// </summary>
        private static float _songSpeed = 1f;

        [SerializeField]
        private TextMeshProUGUI _subHeader;
        [SerializeField]
        private DifficultyRing _difficultyRing;
        [SerializeField]
        private TMP_InputField _speedInput;
        [SerializeField]
        private TextMeshProUGUI _loadingPhrase;

        [Space]
        [SerializeField]
        private TextMeshProUGUI _songTitleText;
        [SerializeField]
        private TextMeshProUGUI _artistText;
        [SerializeField]
        private Image _sourceIcon;

        [Space]
        [SerializeField]
        private TextMeshProUGUI _headerText;

        private double _tempo;

        private void Awake()
        {
            _speedInput.onValueChanged.AddListener(_ => ShowTempo());
        }

        private async UniTaskVoid LoadTempo(SongEntry song)
        {
            _tempo = 0;
            ShowTempo();

            double tempo = 0;
            try
            {
                await UniTask.RunOnThreadPool(() =>
                {
                    var chart = song.LoadChart();
                    if (chart != null)
                    {
                        tempo = SongTempo.GetMain(chart.SyncTrack, chart.GetEndTime());
                    }
                });
            }
            catch (Exception e)
            {
                YargLogger.LogException(e, "Failed to read the tempo of the song!");
            }

            // The song may have been closed or changed in the meantime
            if (this == null || GlobalVariables.State.CurrentSong != song)
            {
                return;
            }

            _tempo = tempo;
            ShowTempo();
        }

        private void ShowTempo()
        {
            float speed = ParseSpeedPercent(_speedInput.text) / 100f;
            string artist = GlobalVariables.State.CurrentSong.Artist;
            _artistText.text = _tempo > 0 ? $"{artist}   <color=white>{_tempo * speed:0} BPM</color>" : artist;
        }

        private void OnEnable()
        {
            var state = GlobalVariables.State;
            var song = state.CurrentSong;

            string subHeaderKey = state.IsPractice ? "Practice" : "Quickplay";
            _subHeader.text = Localize.Key("Menu.Main.Options", subHeaderKey);
            _headerText.text = Localize.Key("Menu.DifficultySelect", "Band.Title");

            int speedPercent = Mathf.RoundToInt(_songSpeed * 100f);
            _speedInput.text = $"{speedPercent}%";

            LoadTempo(song).Forget();

            _songTitleText.text = song.Name;
            _loadingPhrase.text = RichTextUtils.StripRichTextTags(song.LoadingPhrase, RichTextTags.BadTags | RichTextTags.Subscript | RichTextTags.Superscript);

            _sourceIcon.sprite = SongSources.SourceToIcon(song.Source);
            bool hasSourceIcon = _sourceIcon.sprite != null;
            _sourceIcon.gameObject.SetActive(hasSourceIcon);

            var songs = Setlist.IsPlaying
                ? Setlist.ResolveRemainingSongs()
                : new List<SongEntry> { song };
            bool isCareer = state.CurrentCareer is not null;
            MenuManager.Instance.Overshell.OpenSong(
                new SongChoice(songs, song, isCareer),
                ringTemplate: _difficultyRing,
                startSong: LoadGameplay,
                exitMenu: MenuManager.Instance.PopMenu);
        }

        private void OnDisable()
        {
            MenuManager.Instance.Overshell.CloseStrip();
        }

        private void LoadGameplay()
        {
            _songSpeed = ParseSpeedPercent(_speedInput.text) / 100f;
            GlobalVariables.State.SongSpeed = _songSpeed;

            GlobalVariables.Instance.LoadScene(SceneIndex.Gameplay);
        }

        private static float ParseSpeedPercent(string text)
        {
            string typed = text.TrimEnd('%');
            bool parsed = float.TryParse(typed, NumberStyles.Number, null, out float typedPercent);
            float percent = parsed ? typedPercent : DEFAULT_SPEED_PERCENT;
            return Mathf.Clamp(percent, MIN_SPEED_PERCENT, MAX_SPEED_PERCENT);
        }

        public void SongSpeedEndEdit(string text)
        {
            int wholePercent = (int) ParseSpeedPercent(text);

            _speedInput.SetTextWithoutNotify($"{wholePercent}%");
        }
    }
}
