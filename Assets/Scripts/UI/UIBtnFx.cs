using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Stormwatch.UI
{
    /// <summary>Smooth hover/press scale spring animation for all uGUI buttons (uses unscaled time, works while paused).</summary>
    public class UIBtnFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public float hoverScale = 1.045f;
        public float pressScale = 0.945f;
        public float smoothTime = 0.055f;

        private Vector3 _baseScale = Vector3.one;
        private bool _hover;
        private bool _pressed;
        private float _current = 1f;
        private float _vel;

        private void Awake()
        {
            _baseScale = transform.localScale;
        }

        public void OnPointerEnter(PointerEventData e) { _hover = true; }
        public void OnPointerExit(PointerEventData e) { _hover = false; _pressed = false; }
        public void OnPointerDown(PointerEventData e) { _pressed = true; }
        public void OnPointerUp(PointerEventData e) { _pressed = false; }

        private void OnDisable()
        {
            _hover = false;
            _pressed = false;
            _current = 1f;
            _vel = 0f;
            transform.localScale = _baseScale;
        }

        private void Update()
        {
            float target = _pressed ? pressScale : (_hover ? hoverScale : 1f);
            _current = Mathf.SmoothDamp(_current, target, ref _vel, smoothTime, 12f, Time.unscaledDeltaTime);
            transform.localScale = _baseScale * _current;
        }
    }

    /// <summary>
    /// Fade + pop / slide-in entrance animation for HUD cards, modals & overlays.
    /// Plays automatically every time its GameObject is enabled (screen transitions, winch/radio banners).
    /// </summary>
    public class PanelPop : MonoBehaviour
    {
        public float duration = 0.22f;
        public float startScale = 0.94f;
        public float startOffsetY = -16f;

        private CanvasGroup _cg;
        private RectTransform _rt;
        private Vector2 _basePos;
        private float _t;
        private bool _init;

        private void EnsureInit()
        {
            if (_init) return;
            _init = true;
            _cg = GetComponent<CanvasGroup>();
            if (_cg == null) _cg = gameObject.AddComponent<CanvasGroup>();
            _rt = transform as RectTransform;
            if (_rt != null) _basePos = _rt.anchoredPosition;
        }

        private void OnEnable()
        {
            EnsureInit();
            _t = 0f;
            Apply(0f);
        }

        private void Update()
        {
            EnsureInit();
            if (_t >= duration) return;
            _t = Mathf.Min(duration, _t + Time.unscaledDeltaTime);
            float k = duration > 0.001f ? _t / duration : 1f;
            Apply(k);
        }

        private void Apply(float k)
        {
            float ease = 1f - Mathf.Pow(1f - k, 3f);
            if (_cg != null) _cg.alpha = Mathf.Clamp01(k * 1.9f);
            if (_rt != null)
            {
                float s = startScale + (1f - startScale) * ease;
                _rt.localScale = new Vector3(s, s, 1f);
                _rt.anchoredPosition = _basePos + new Vector2(0f, startOffsetY * (1f - ease));
            }
        }
    }
}
