using Cysharp.Text;
using TMPro;
using UnityEngine;
using YARG.Core.Chart;
using YARG.Helpers;

namespace YARG.Gameplay.HUD
{
    /// <summary>
    /// Shows the tempo that is being played right now, and the song speed if it was changed.
    /// </summary>
    public class TempoDisplay : MonoBehaviour
    {
        private GameManager     _gameManager;
        private TextMeshProUGUI _text;
        private SyncTrack       _sync;

        private double _bpm;
        private float  _speed;

        /// <summary>
        /// Adds a line with the tempo below the given line, in the same style.
        /// </summary>
        public static void AddBelow(Transform line, GameManager gameManager, SyncTrack sync)
        {
            var copy = Instantiate(line.gameObject, line.parent);
            copy.name = "Tempo Line";
            copy.transform.SetSiblingIndex(line.GetSiblingIndex() + 1);

            var display = copy.AddComponent<TempoDisplay>();
            display._gameManager = gameManager;
            display._text = copy.GetComponentInChildren<TextMeshProUGUI>(true);
            display._text.text = string.Empty;
            display._sync = sync;
        }

        private void Update()
        {
            if (_gameManager.Players is null)
            {
                return;
            }

            float speed = _gameManager.SongSpeed;
            double bpm = SongTempo.GetSteady(_sync, _gameManager.SongTime, speed, _bpm);
            if (speed == _speed && bpm == _bpm)
            {
                return;
            }

            _speed = speed;
            _bpm = bpm;

            if (Mathf.Approximately(speed, 1f))
            {
                _text.SetTextFormat("{0:0} BPM", _bpm);
            }
            else
            {
                _text.SetTextFormat("{0:0} BPM ({1:0}%)", _bpm, speed * 100f);
            }
        }
    }
}
