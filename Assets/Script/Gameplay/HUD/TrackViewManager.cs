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

        // How much of the screen the drum sheet gets when there are highways next to it
        private const float SHARED_SHEET_RIGHT = 0.6f;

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
            if (!SettingsManager.Settings.DrumSheetMusicView.Value)
            {
                return;
            }

            // There's room for one sheet. Someone at a real kit needs it more than a bot does.
            DrumsPlayer drumsPlayer = null;
            bool hasOtherHighways = false;
            bool hasVocals = false;
            foreach (var player in GameManager.Players)
            {
                if (player is DrumsPlayer drums &&
                    (drumsPlayer == null || drumsPlayer.Player.Profile.IsBot && !drums.Player.Profile.IsBot))
                {
                    drumsPlayer = drums;
                }

                hasVocals |= player is not TrackPlayer;
            }

            if (drumsPlayer == null)
            {
                return;
            }

            foreach (var player in GameManager.Players)
            {
                hasOtherHighways |= player is TrackPlayer && player != drumsPlayer;
            }

            float right = hasOtherHighways ? SHARED_SHEET_RIGHT : DrumSheetView.DEFAULT_RIGHT;
            // The singer's multiplier hangs below the vocal track
            float top = hasVocals
                ? Mathf.Min(DrumSheetView.DEFAULT_TOP, GameManager.VocalTrack.GetVocalLayoutRect().yMin - 0.09f)
                : DrumSheetView.DEFAULT_TOP;

            var sheetView = DrumSheetView.Create(transform, GameManager.Chart, drumsPlayer.NoteTrack.Instrument,
                SettingsManager.Settings.DrumSheetMeasuresPerLine.Value,
                SettingsManager.Settings.DrumSheetPerfectTiming.Value / 1000.0,
                SettingsManager.Settings.DrumSheetCloseTiming.Value / 1000.0);
            sheetView.SetArea(right, top);
            sheetView.FollowPlayer(GameManager, drumsPlayer);

            // The drummer's highway and the elements attached to it would be in the way
            _highwayCameraRendering.HideHighway(drumsPlayer, hasOtherHighways ? SHARED_SHEET_RIGHT : 0f);
            drumsPlayer.HideHighwayElements();
        }

        protected override void GameplayDestroy()
        {
        }
    }
}
