using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MomsComing
{
    // Runtime binding also covers the settings prefab shared by both menus.
    public sealed class MenuSound : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        private Selectable control;
        private float nextSound;

        internal static void Bind(Button button, Cue? click = Cue.Confirm)
        {
            button.gameObject.AddComponent<MenuSound>().control = button;
            if (click.HasValue) button.onClick.AddListener(() => SoundManager.PlayUI(click.Value));
        }

        internal static void Bind(Slider slider)
        {
            var audio = slider.gameObject.AddComponent<MenuSound>();
            audio.control = slider;
            slider.onValueChanged.AddListener(_ => audio.CursorSound());
        }

        public void OnPointerEnter(PointerEventData data) => CursorSound();
        public void OnSelect(BaseEventData data) => CursorSound();

        private void CursorSound()
        {
            if (!control || !control.IsInteractable() || Time.unscaledTime < nextSound) return;
            nextSound = Time.unscaledTime + .12f;
            SoundManager.PlayUI(Cue.Cursor);
        }
    }
}
