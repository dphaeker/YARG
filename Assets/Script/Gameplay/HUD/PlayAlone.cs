#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YARG.Core.Chart;

namespace YARG.Gameplay.HUD
{
    /// <summary>
    /// Practice charts can mark stretches where the drummer keeps time alone: "play_alone" and "play_together" in the
    /// EVENTS track. A scrolling highway or a moving cursor is as good as a click, so the screen is covered there.
    /// The metronome is silent there too, and in the whole song with "own_click" (the song has a click of its own).
    /// </summary>
    public sealed class PlayAlone : MonoBehaviour
    {
        private const string ALONE = "play_alone";
        private const string TOGETHER = "play_together";
        private const string OWN_CLICK = "own_click";

        private GameManager _gameManager = null!;
        private Canvas _canvas = null!;
        private List<(double Start, double End)> _stretches = null!;

        public static void Create(GameManager gameManager, SongChart chart)
        {
            var stretches = GetStretches(chart.GlobalEvents);
            // Whoever watches a replay isn't keeping time
            if (stretches.Count == 0 || gameManager.IsReplay)
            {
                return;
            }

            var cover = new GameObject("Play Alone").AddComponent<PlayAlone>();
            cover._gameManager = gameManager;
            cover._stretches = stretches;
            cover.Build();
        }

        /// <summary>Whether the metronome should stay silent at this time.</summary>
        public static bool IsSilent(List<TextEvent> events, List<(double Start, double End)> stretches, double time)
        {
            foreach (var (start, end) in stretches)
            {
                if (time >= start - 0.001 && time < end - 0.001)
                {
                    return true;
                }
            }

            return events.Exists(e => e.Text == OWN_CLICK);
        }

        public static List<(double Start, double End)> GetStretches(List<TextEvent> events)
        {
            var stretches = new List<(double Start, double End)>();
            double? start = null;
            foreach (var textEvent in events)
            {
                if (textEvent.Text == ALONE)
                {
                    start ??= textEvent.Time;
                }
                else if (textEvent.Text == TOGETHER && start != null)
                {
                    stretches.Add((start.Value, textEvent.Time));
                    start = null;
                }
            }

            if (start != null)
            {
                stretches.Add((start.Value, double.MaxValue));
            }

            return stretches;
        }

        private void Build()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 400;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var back = NewChild("Back");
            back.gameObject.AddComponent<Image>().color = new Color(0.027f, 0.04f, 0.07f, 1f);

            var label = NewChild("Text").gameObject.AddComponent<TextMeshProUGUI>();
            label.text = "You're on your own\n<size=45%>Keep playing until the notes come back</size>";
            label.fontSize = 96f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;

            _canvas.enabled = false;
        }

        private RectTransform NewChild(string childName)
        {
            var rect = new GameObject(childName, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private void Update()
        {
            bool cover = false;
            // The pause menu has to stay usable
            if (!_gameManager.Paused)
            {
                double time = _gameManager.VisualTime;
                foreach (var (start, end) in _stretches)
                {
                    cover |= time >= start && time < end;
                }
            }

            if (_canvas.enabled != cover)
            {
                _canvas.enabled = cover;
            }
        }
    }
}
