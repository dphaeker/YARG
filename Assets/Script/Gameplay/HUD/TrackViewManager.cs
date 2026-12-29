using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YARG.Gameplay.HUD.DrumSheet;
using YARG.Gameplay.HUD.PartSheet;
using YARG.Gameplay.HUD.Sheet;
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

        private const int MAX_SHEETS = 4;
        private const float SHEET_GAP = 0.01f;
        private const float SHEET_RIGHT_OF_VOCALS = 0.81f;

        // How much of the screen the sheets get when there are highways next to them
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
            // Someone with a real instrument needs a sheet more than a bot does
            var players = GameManager.Players.OrderBy(player => player.Player.Profile.IsBot).ToList();
            var singers = players.OfType<VocalsPlayer>().ToList();

            // One sheet of music is enough for everyone who plays drums, and for everyone who sings
            var sheetPlayers = new List<BasePlayer>();
            if (singers.Count > 0 && SettingsManager.Settings.VocalSheetMusicView.Value)
            {
                sheetPlayers.Add(singers[0]);
            }

            sheetPlayers.AddRange(players.OfType<ProGuitarPlayer>().Where(player => !player.IsBassPart && GetView(player) != PartView.Highway));
            sheetPlayers.AddRange(players.OfType<ProGuitarPlayer>().Where(player => player.IsBassPart && GetView(player) != PartView.Highway));
            var drummer = players.OfType<DrumsPlayer>().FirstOrDefault();
            if (drummer != null && SettingsManager.Settings.DrumSheetMusicView.Value)
            {
                sheetPlayers.Add(drummer);
            }

            // Bots are the first to go back to a highway if there isn't enough room
            while (sheetPlayers.Count > MAX_SHEETS)
            {
                int bot = sheetPlayers.FindLastIndex(player => player.Player.Profile.IsBot);
                sheetPlayers.RemoveAt(bot >= 0 ? bot : sheetPlayers.Count - 1);
            }

            if (sheetPlayers.Count == 0)
            {
                return;
            }

            bool hasOtherHighways = players.Any(player => player is TrackPlayer && !sheetPlayers.Contains(player));
            bool hasVocalTrack = singers.Count > 0 && !sheetPlayers.Contains(singers[0]);

            float right = hasOtherHighways ? SHARED_SHEET_RIGHT : SheetView.DEFAULT_RIGHT;
            // The singer's multiplier hangs below the vocal track
            float top = hasVocalTrack
                ? Mathf.Min(SheetView.DEFAULT_TOP, GameManager.VocalTrack.GetVocalLayoutRect().yMin - 0.14f)
                : SheetView.DEFAULT_TOP;
            if (hasVocalTrack)
            {
                // The score is next to the sheets then, instead of above them
                right = Mathf.Min(right, SHEET_RIGHT_OF_VOCALS);
            }

            var page = Rect.MinMaxRect(SheetView.LEFT, SheetView.BOTTOM, right, top);
            if (GameManager.IsPractice)
            {
                page = SheetView.MakeRoomForPracticeControls(page);
            }

            // Two sheets go below each other, and more of them also next to each other
            int columns = sheetPlayers.Count > 2 ? 2 : 1;
            int lines = (sheetPlayers.Count + columns - 1) / columns;
            int rowCount = sheetPlayers.Count == 1 ? 3 : 2;
            for (int i = 0; i < sheetPlayers.Count; i++)
            {
                // The last one gets the whole width if there's nothing next to it
                bool isAlone = i % columns == 0 && i == sheetPlayers.Count - 1;
                float width = (page.width - SHEET_GAP * (columns - 1)) / columns;
                float height = (page.height - SHEET_GAP * (lines - 1)) / lines;
                var area = new Rect(page.xMin + i % columns * (width + SHEET_GAP),
                    page.yMax - height - i / columns * (height + SHEET_GAP), isAlone ? page.width : width, height);
                CreateSheet(sheetPlayers[i], singers, area, rowCount);

                // The player's highway and the elements attached to it would be in the way
                if (sheetPlayers[i] is TrackPlayer trackPlayer)
                {
                    _highwayCameraRendering.HideHighway(trackPlayer, hasOtherHighways ? SHARED_SHEET_RIGHT : 0f);
                    trackPlayer.HideHighwayElements();
                }
                else
                {
                    _highwayCameraRendering.HideVocalTrack();
                    _vocalHudParent.gameObject.AddComponent<CanvasGroup>().alpha = 0f;
                }
            }
        }

        private static PartView GetView(ProGuitarPlayer player)
        {
            return player.IsBassPart
                ? SettingsManager.Settings.BassView.Value
                : SettingsManager.Settings.GuitarView.Value;
        }

        private void CreateSheet(BasePlayer player, IReadOnlyList<VocalsPlayer> singers, Rect area, int rowCount)
        {
            var settings = SettingsManager.Settings;
            switch (player)
            {
                case DrumsPlayer drums:
                    DrumSheetView.Create(transform, GameManager.Chart, drums.NoteTrack.Instrument, area, rowCount,
                        settings.DrumSheetMeasuresPerLine.Value,
                        settings.DrumSheetPerfectTiming.Value / 1000.0,
                        settings.DrumSheetCloseTiming.Value / 1000.0).FollowPlayer(GameManager, drums);
                    break;
                case ProGuitarPlayer guitar:
                    GuitarSheetView.Create(transform, GameManager, guitar,
                        GetView(guitar) == PartView.Tab ? PartSheetNotation.Tab : PartSheetNotation.Staff, area, rowCount,
                        settings.PartSheetMeasuresPerLine.Value);
                    break;
                case VocalsPlayer:
                    VocalSheetView.Create(transform, GameManager, singers, area, rowCount,
                        settings.PartSheetMeasuresPerLine.Value);
                    break;
            }
        }

        protected override void GameplayDestroy()
        {
        }
    }
}
