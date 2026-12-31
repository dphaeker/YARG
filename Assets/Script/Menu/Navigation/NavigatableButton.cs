using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace YARG.Menu.Navigation
{
    public sealed class NavigatableButton : NavigatableBehaviour
    {
        [SerializeField]
        private Button.ButtonClickedEvent _onClick = new();

        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            Confirm();
        }

        public override void Confirm()
        {
            _onClick.Invoke();
        }

        public void RemoveOnClickListeners()
        {
            _onClick.RemoveAllListeners();
        }

        /// <summary>
        /// Replaces everything the button does, including what was set up in the prefab.
        /// </summary>
        public void ReplaceOnClick(UnityAction action)
        {
            _onClick = new Button.ButtonClickedEvent();
            _onClick.AddListener(action);
        }

        public bool Calls(string methodName)
        {
            for (int i = 0; i < _onClick.GetPersistentEventCount(); i++)
            {
                if (_onClick.GetPersistentMethodName(i) == methodName)
                {
                    return true;
                }
            }

            return false;
        }

        public void SetOnClickEvent(UnityAction a)
        {
            _onClick.RemoveAllListeners();
            _onClick.AddListener(a);
        }
    }
}