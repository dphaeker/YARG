using System.Linq;
using TMPro;
using UnityEngine;
using YARG.Localization;
using YARG.Menu.Navigation;

namespace YARG.Gameplay.HUD
{
    /// <summary>
    /// The "Slower" and "Faster" buttons of the pause menus. Each shows the speed it leads to.
    /// </summary>
    public class PauseSpeedButtons : MonoBehaviour
    {
        private const int STEP = 5;
        private const int MIN  = 25;
        private const int MAX  = 200;

        private GameManager     _gameManager;
        private TextMeshProUGUI _slower;
        private TextMeshProUGUI _faster;

        /// <summary>
        /// Adds the buttons above "Settings", if the menu has it.
        /// </summary>
        public static void AddTo(GenericPause menu, GameManager gameManager)
        {
            var settings = menu.GetComponentsInChildren<NavigatableButton>(true)
                .FirstOrDefault(button => button.Calls(nameof(GenericPause.OpenQuickSettings)));
            var group = menu.GetComponentInChildren<NavigationGroup>(true);
            if (settings == null || group == null)
            {
                return;
            }

            var buttons = menu.gameObject.AddComponent<PauseSpeedButtons>();
            buttons._gameManager = gameManager;
            buttons._slower = buttons.AddButton(settings, group, "Slower", -STEP);
            buttons._faster = buttons.AddButton(settings, group, "Faster", STEP);
            buttons.UpdateText();
        }

        private TextMeshProUGUI AddButton(NavigatableButton settings, NavigationGroup group, string buttonName, int step)
        {
            var button = Instantiate(settings, settings.transform.parent);
            button.name = buttonName;
            button.transform.SetSiblingIndex(settings.transform.GetSiblingIndex());
            button.ReplaceOnClick(() => Change(step));

            // It would write "Settings" on the button again
            foreach (var option in button.GetComponentsInChildren<GenericPauseOption>(true))
            {
                DestroyImmediate(option);
            }

            // The group finds its buttons by itself if it hasn't woken up yet
            int index = group.Navigatables.ToList().IndexOf(settings);
            if (index >= 0)
            {
                group.InsertNavigatable(index, button);
            }

            return button.GetComponentInChildren<TextMeshProUGUI>(true);
        }

        private void OnEnable()
        {
            if (_gameManager != null)
            {
                UpdateText();
            }
        }

        private int GetNext(int step)
        {
            int current = Mathf.RoundToInt(_gameManager.SongSpeed * 100f);

            // From an odd speed like 72%, go to the next step first
            int next = step < 0
                ? Mathf.CeilToInt((current + step) / (float) STEP) * STEP
                : Mathf.FloorToInt((current + step) / (float) STEP) * STEP;
            return Mathf.Clamp(next, Mathf.Min(MIN, current), Mathf.Max(MAX, current));
        }

        private void Change(int step)
        {
            _gameManager.ChangeSongSpeedFromPause(GetNext(step) / 100f);
            UpdateText();
        }

        private void UpdateText()
        {
            _slower.text = Localize.KeyFormat("Menu.Pause.Speed.Slower", Localize.Percent(GetNext(-STEP) / 100f));
            _faster.text = Localize.KeyFormat("Menu.Pause.Speed.Faster", Localize.Percent(GetNext(STEP) / 100f));
        }
    }
}
