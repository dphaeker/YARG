using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using YARG.Helpers;
using YARG.Input;
using YARG.Input.Bindings;
using YARG.Localization;
using YARG.Menu.Persistent;
using YARG.Menu.ProfileList;

namespace YARG.Menu.Dialogs
{
    // Lets the player click a drum on the kit and then play the note to bind to it, in any order
    public partial class EliteDrumsBindingDialog
    {
        private const string LOCALIZATION_PREFIX = "Menu.Dialog.FriendlyBindingDialog";

        private const float KIT_SCALE = 1.55f;

        private static readonly Vector2 _kitOffset    = new(-330f, 35f);
        private static readonly Vector2 _listPosition = new(370f, 65f);
        private static readonly Vector2 _rowSize      = new(700f, 62f);

        private static readonly Color _rowColor         = new(1f, 1f, 1f, 0.06f);
        private static readonly Color _rowSelectedColor = new(1f, 1f, 1f, 0.3f);

        private sealed class Drum
        {
            public readonly string ActionKey;
            public readonly string NameKey;

            // Where the drum is on the kit image, from (0, 0) at the bottom left to (1, 1) at the top right
            public readonly Rect Area;

            public Image           Highlight;
            public Image           Row;
            public TextMeshProUGUI KitLabel;
            public TextMeshProUGUI ListLabel;

            public readonly List<Button>        Buttons  = new();
            public readonly List<ButtonControl> Controls = new();

            public string Name => Localize.Key(LOCALIZATION_PREFIX, "Drums", NameKey);

            public Drum(string actionKey, string nameKey, Rect area, params int[] standardNotes)
            {
                ActionKey = actionKey;
                NameKey = nameKey;
                Area = area;
                StandardNotes = standardNotes;
            }

            // The General MIDI notes that Roland, Alesis, Yamaha and most other kits send for every zone of this drum
            public readonly int[] StandardNotes;
        }

        private readonly List<Drum> _drums = new()
        {
            new(ActionStrings.DRUMS_KICK,          "Kick",      Rect.MinMaxRect(0.290f, 0.117f, 0.460f, 0.282f), 35, 36),
            new(ActionStrings.ELITE_DRUMS_4L_RED,  "Snare",     Rect.MinMaxRect(0.050f, 0.507f, 0.232f, 0.682f), 37, 38, 39, 40),
            new(ActionStrings.ELITE_DRUMS_4L_YCYM, "HiHat",     Rect.MinMaxRect(0.137f, 0.798f, 0.435f, 0.938f), 42, 22, 46, 26),
            new(ActionStrings.ELITE_DRUMS_4L_YTOM, "HighTom",   Rect.MinMaxRect(0.272f, 0.584f, 0.454f, 0.760f), 48, 50),
            new(ActionStrings.ELITE_DRUMS_4L_BTOM, "MiddleTom", Rect.MinMaxRect(0.483f, 0.527f, 0.665f, 0.702f), 45, 47),
            new(ActionStrings.ELITE_DRUMS_4L_GTOM, "FloorTom",  Rect.MinMaxRect(0.603f, 0.356f, 0.786f, 0.531f), 43, 58, 41, 39),
            new(ActionStrings.ELITE_DRUMS_4L_BCYM, "Ride",      Rect.MinMaxRect(0.544f, 0.849f, 0.842f, 0.988f), 51, 59, 53),
            new(ActionStrings.ELITE_DRUMS_4L_GCYM, "Crash",     Rect.MinMaxRect(0.687f, 0.676f, 0.985f, 0.815f), 49, 55, 57, 52),
        };

        private CancellationTokenSource _pickerTokenSource;

        private const int HI_HAT_PEDAL_NOTE = 44;

        private readonly List<Button> _otherButtons = new();

        private GameObject _drumList;
        private Drum       _selectedDrum;

        // The first note played for a selected drum replaces its notes, and the ones after that are added to it,
        // since a drum can send a different note for each zone (bow, edge, rim, open or closed hi-hat...)
        private bool _addToSelectedDrum;
        private bool       _pickerActive;
        private bool       _listening;

        private void InitializePicker()
        {
            _pickerTokenSource = new CancellationTokenSource();
            _pickerActive = true;

            Message.text = Localize.Key(LOCALIZATION_PREFIX, "PickDrum");
            _startButton.Text.text = Localize.Key(LOCALIZATION_PREFIX, "BindAll");
            _cancelButton.Text.text = Localize.Key(LOCALIZATION_PREFIX, "Done");

            var kit = _proDrumsKit.rectTransform;
            kit.localScale = Vector3.one * KIT_SCALE;
            kit.anchoredPosition += _kitOffset;

            _drumList = new GameObject("Drum List", typeof(RectTransform));
            _drumList.transform.SetParent(kit.parent, false);
            ((RectTransform) _drumList.transform).anchoredPosition = _listPosition;

            for (int i = 0; i < _drums.Count; i++)
            {
                var drum = _drums[i];
                drum.Highlight = GetHighlightByName(_mode, drum.ActionKey);

                CreateKitButton(drum);
                CreateListRow(drum, ((_drums.Count - 1) / 2f - i) * (_rowSize.y + 8f));
            }

            // One click for the notes most kits send, with every zone of each drum
            var standard = CreateButton(null, _drumList.transform,
                new Vector2(0f, ((_drums.Count - 1) / 2f - _drums.Count) * (_rowSize.y + 8f) - 8f), _rowSize,
                UseStandardNotes);
            standard.color = _rowSelectedColor;
            var standardLabel = CreateLabel(standard.transform, TextAlignmentOptions.Center, 24f);
            standardLabel.text = Localize.Key(LOCALIZATION_PREFIX, "UseStandardNotes");

            RefreshDrums();
        }

        private void CreateKitButton(Drum drum)
        {
            var kit = _proDrumsKit.rectTransform;

            // The image keeps its aspect ratio, so it doesn't fill the whole rect
            var spriteSize = _proDrumsKit.sprite.rect.size;
            var imageSize = spriteSize * Mathf.Min(kit.rect.width / spriteSize.x, kit.rect.height / spriteSize.y);

            var image = CreateButton(drum, kit, (drum.Area.center - Vector2.one / 2f) * imageSize,
                drum.Area.size * imageSize, () => SelectDrum(drum));
            image.color = Color.clear;

            drum.KitLabel = CreateLabel(image.transform, TextAlignmentOptions.Center, 4f);
            drum.KitLabel.color = Color.black;

            // Keep clear of the bolt in the middle of the cymbals
            if (drum.Area.width > drum.Area.height * 1.5f)
            {
                drum.KitLabel.rectTransform.anchorMax = new Vector2(1f, 0.55f);
            }

            drum.KitLabel.fontStyle = FontStyles.Bold;
            drum.KitLabel.enableAutoSizing = true;
            drum.KitLabel.fontSizeMin = 8f;
            drum.KitLabel.fontSizeMax = 20f;
        }

        private void CreateListRow(Drum drum, float y)
        {
            drum.Row = CreateButton(drum, _drumList.transform, new Vector2(0f, y), _rowSize, () => SelectDrum(drum));

            var name = CreateLabel(drum.Row.transform, TextAlignmentOptions.Left, 24f);
            name.text = drum.Name;

            drum.ListLabel = CreateLabel(drum.Row.transform, TextAlignmentOptions.Right, 24f);
        }

        private Image CreateButton(Drum drum, Transform parent, Vector2 position, Vector2 size, Action onClick)
        {
            var buttonObject = new GameObject(drum?.NameKey ?? "Standard Notes", typeof(RectTransform), typeof(Image),
                typeof(Button));

            var rect = (RectTransform) buttonObject.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var button = buttonObject.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            button.onClick.AddListener(() => onClick());
            if (drum != null)
            {
                drum.Buttons.Add(button);
            }
            else
            {
                _otherButtons.Add(button);
            }

            return buttonObject.GetComponent<Image>();
        }

        private TextMeshProUGUI CreateLabel(Transform parent, TextAlignmentOptions alignment, float padding)
        {
            var labelObject = new GameObject("Label", typeof(RectTransform));

            var rect = (RectTransform) labelObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, 0f);
            rect.offsetMax = new Vector2(-padding, 0f);

            var label = labelObject.AddComponent<TextMeshProUGUI>();
            label.font = Message.font;
            label.fontSize = 30f;
            label.alignment = alignment;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            return label;
        }

        private void SelectDrum(Drum drum)
        {
            if (!_pickerActive)
            {
                return;
            }

            _selectedDrum = drum;
            _addToSelectedDrum = false;
            Message.text = Localize.KeyFormat((LOCALIZATION_PREFIX, "PlayNote"), drum.Name);

            // If it's already listening, the next note simply goes to the newly selected drum
            if (!_listening)
            {
                ListenForNote(_pickerTokenSource.Token).Forget();
            }
        }

        private async UniTaskVoid ListenForNote(CancellationToken token)
        {
            _listening = true;

            try
            {
                while (_selectedDrum != null)
                {
                    var controls = await InputControlBindingHelper.Instance.GetControl(Controller, token,
                        BindingType.Impulse);

                    if (_selectedDrum != null && controls.Find(CanBindControl) is ButtonControl note)
                    {
                        BindNote(_selectedDrum, note);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The dialog was closed, or the player chose to go through every drum
            }
            finally
            {
                _listening = false;
            }
        }

        private void BindNote(Drum drum, ButtonControl note)
        {
            var config = CreateButtonConfig(note);

            // A note can only play one drum, so take it away from any other
            foreach (var other in _drums)
            {
                var binding = GetBinding(other);
                foreach (var single in binding.Bindings.Where(i =>
                    string.Equals(i.ControlPath, config.ControlPath, StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    binding.RemoveBinding(single);
                }
            }

            var drumBinding = GetBinding(drum);
            if (!_addToSelectedDrum)
            {
                drumBinding.ClearBindings();
            }

            drumBinding.AddBinding(new ReusableSingleButtonBinding(config));

            // Keep listening, so the other zones of the same drum can be added
            _addToSelectedDrum = true;
            RefreshDrums();

            Message.text = Localize.KeyFormat((LOCALIZATION_PREFIX, "NoteSet"), drum.Name,
                string.Join(", ", drum.Controls.Select(GetNoteName)));
        }

        private void UseStandardNotes()
        {
            if (!_pickerActive)
            {
                return;
            }

            _selectedDrum = null;

            var set = new List<string>();
            foreach (var drum in _drums)
            {
                var binding = GetBinding(drum);
                binding.ClearBindings();

                foreach (int number in drum.StandardNotes)
                {
                    // A note on one drum isn't also put on another (39 is a hand clap or a low floor tom)
                    if (_drums.TakeWhile(i => i != drum).Any(i => i.StandardNotes.Contains(number)))
                    {
                        continue;
                    }

                    binding.AddBinding(new ReusableSingleButtonBinding(StandardNoteConfig(number)));
                }
            }

            // The hi-hat pedal has no drum of its own on the 4-lane kit, but the full drum part has pedal notes
            var stompBinding = GetBinding(ActionStrings.ELITE_DRUMS_STOMP);
            stompBinding.ClearBindings();
            stompBinding.AddBinding(new ReusableSingleButtonBinding(StandardNoteConfig(HI_HAT_PEDAL_NOTE)));

            RefreshDrums();
            Message.text = Localize.Key(LOCALIZATION_PREFIX, "StandardNotesSet");
        }

        // MIDI drum notes have the same name on every kit, so this doesn't need the kit to be connected
        private static ReusableSingleButtonBindingConfig StandardNoteConfig(int number)
        {
            return new ReusableSingleButtonBindingConfig(ControllerFamily.MidiDevice, $"note{number:000}");
        }

        private ReusableButtonBinding GetBinding(Drum drum) => GetBinding(drum.ActionKey);

        private ReusableButtonBinding GetBinding(string actionKey)
        {
            if (!_bindingSet.Bindings.TryGetValue(actionKey, out var binding))
            {
                binding = new ReusableButtonBinding(ReusableBindingSetTemplates.ELITE_DRUMS[actionKey]);
                _bindingSet.AddBinding(actionKey, binding);
            }

            return (ReusableButtonBinding) binding;
        }

        private static string GetNoteName(InputControl control)
        {
            return string.IsNullOrEmpty(control.shortDisplayName) ? control.displayName : control.shortDisplayName;
        }

        private void RefreshDrums()
        {
            foreach (var drum in _drums)
            {
                var controls = GetBinding(drum).Bindings
                    .Select(i => i.FindControl(Controller))
                    .Where(i => i != null)
                    .ToList();

                drum.Controls.Clear();
                drum.Controls.AddRange(controls.OfType<ButtonControl>());

                string notes = string.Join(", ", controls.Select(GetNoteName));
                drum.KitLabel.text = notes;
                drum.ListLabel.text = notes.Length > 0 ? notes : Localize.Key(LOCALIZATION_PREFIX, "NoNote");
            }
        }

        private void Update()
        {
            if (!_pickerActive)
            {
                return;
            }

            foreach (var drum in _drums)
            {
                bool lit = drum == _selectedDrum || drum.Controls.Any(i => i.isPressed);
                drum.Highlight.gameObject.SetActive(lit);
                drum.Row.color = lit ? _rowSelectedColor : _rowColor;
            }
        }

        public override async void OnStartButtonPressed()
        {
            if (_pickerActive)
            {
                StopPicking();

                // Only one thing can listen for input at a time
                await UniTask.WaitUntil(() => !_listening);
                if (!IsOpen)
                {
                    return;
                }
            }

            base.OnStartButtonPressed();
        }

        private void StopPicking()
        {
            _pickerActive = false;
            _selectedDrum = null;
            _pickerTokenSource?.Cancel();

            foreach (var drum in _drums)
            {
                drum.Highlight.gameObject.SetActive(false);
                drum.Row.color = _rowColor;

                foreach (var button in drum.Buttons)
                {
                    button.interactable = false;
                }
            }

            foreach (var button in _otherButtons)
            {
                button.interactable = false;
            }

            // The notes are about to change without the labels being told
            HidePicker();

            var kit = _proDrumsKit.rectTransform;
            kit.localScale = Vector3.one;
            kit.anchoredPosition -= _kitOffset;

            Message.text = Localize.Key(LOCALIZATION_PREFIX, "PlayHighlighted");
        }

        private void HidePicker()
        {
            _drumList.SetActive(false);
            foreach (var drum in _drums)
            {
                drum.KitLabel.gameObject.SetActive(false);
            }
        }

        protected override void OnBeforeClose()
        {
            _pickerActive = false;
            _pickerTokenSource?.Cancel();
            base.OnBeforeClose();
        }
    }
}
