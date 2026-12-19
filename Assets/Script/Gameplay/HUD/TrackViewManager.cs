using System.Collections.Generic;
using UnityEngine;
using YARG.Gameplay.HUD.DrumSheet;
using YARG.Gameplay.Player;
using YARG.Gameplay.Visuals;
using YARG.Settings;

namespace YARG.Gameplay.HUD
{
    public class TrackViewManager : GameplayBehaviour
    {
        [Header("Prefabs")]
        [SerializeField]
        private GameObject _trackViewPrefab;
        [SerializeField]
        private GameObject _vocalHudPrefab;
        [SerializeField]
        private HighwayCameraRendering _highwayCameraRendering;

        [Header("References")]
        [SerializeField]
        private RectTransform _vocalImage;
        [SerializeField]
        private Transform _vocalHudParent;

        private readonly List<TrackView> _trackViews = new();

        public TrackView CreateTrackView()
        {
            // Create a track view
            var trackView = Instantiate(_trackViewPrefab, transform).GetComponent<TrackView>();
            trackView.Initialize(_highwayCameraRendering);
            _trackViews.Add(trackView);
            return trackView;
        }

        protected override void GameplayAwake()
        {
        }

        public void CreateVocalTrackView(int highwayIndex)
        {
            _vocalImage.gameObject.SetActive(true);
            GameManager.VocalTrack.InitializeCamera(_vocalImage);
            _highwayCameraRendering.AddVocalTrack(GameManager.VocalTrack, highwayIndex);
        }

        public VocalsPlayerHUD CreateVocalsPlayerHUD()
        {
            var go = Instantiate(_vocalHudPrefab, _vocalHudParent);
            return go.GetComponent<VocalsPlayerHUD>();
        }

        public void AddTrackPlayer(TrackPlayer trackPlayer)
        {
            _highwayCameraRendering.AddTrackPlayer(trackPlayer);
        }

        protected override void OnSongStarted()
        {
            // The sheet takes up most of the screen, so it's only available when playing alone
            if (!SettingsManager.Settings.DrumSheetMusicView.Value || GameManager.Players.Count != 1 ||
                GameManager.Players[0] is not DrumsPlayer drumsPlayer)
            {
                return;
            }

            var sheetView = DrumSheetView.Create(transform, GameManager.Chart, drumsPlayer.NoteTrack.Instrument,
                drumsPlayer.NoteTrack.Difficulty,
                SettingsManager.Settings.DrumSheetMeasuresPerLine.Value,
                SettingsManager.Settings.DrumSheetPerfectTiming.Value / 1000.0,
                SettingsManager.Settings.DrumSheetCloseTiming.Value / 1000.0);
            sheetView.FollowPlayer(GameManager, drumsPlayer);

            // The highway and the elements attached to it would be in the way
            _highwayCameraRendering.SetOutputVisible(false);
            foreach (var trackView in _trackViews)
            {
                trackView.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
            }
        }

        protected override void GameplayDestroy()
        {
        }
    }
}
