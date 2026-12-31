using System;
using System.Collections.Generic;
using Stormwatch.Core;
using Stormwatch.Graphics;
using Stormwatch.Sim;
using Stormwatch.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Stormwatch.UI
{
    /// <summary>
    /// Full Traditional Chinese nautical uGUI HUD with real Microsoft JhengHei OS font,
    /// live rotating phosphor marine radar Texture2D, artificial-horizon inclinometer,
    /// 3D-projected waypoint markers, VHF radio subtitles, title/pause/debrief screens.
    /// </summary>
    public class GameHUD : MonoBehaviour
    {
        public event Action<int> OnStartMission;
        public event Action<WeatherId> OnSelectWeather;
        public event Action OnCycleCamera;
        public event Action OnToggleLight;
        public event Action OnToggleAudio;
        public event Action OnTogglePause;
        public event Action OnRestartMission;
        public event Action OnReturnTitle;
        public event Action<bool> OnSetHighQuality;
        public event Action OnStartExploration;
        public event Action<bool> OnMapModeChanged;
        public event Action OnHomeExplore;
        public event Action OnHomeMissions;
        public event Action OnHomeQuit;
        public event Action OnSettingsChanged;
        public event Action OnAnyButtonClick;
        public event Action OnHelpOpened;

        // Home landing & settings & help UI
        private GameObject _homePanel;
        private GameObject _settingsPanel;
        private GameObject _helpPanel;
        private Text _homeStatusText;
        private Text _setSummaryText;
        private Text _setQualityText, _setWaterText, _setPostText, _setViewText, _setFpsText, _setFoliageText, _setAudioText;
        private Image _setQualityImg, _setWaterImg, _setPostImg, _setAudioImg;
        // HUD guidance / tutorial / damage toast
        private GameObject _guideCard;
        private Text _guideText, _guideSubText;
        private GameObject _tutorialCard;
        private float _tutorialTimer;
        private GameObject _toastCard;
        private Text _toastText;
        private float _toastTimer;
        private float _lastHullShown = 100f;
        private Text _audioBtnText;
        private bool _tutorialShownOnce;
        // Exclusive modal state (never show Pause + Settings/Help at the same time)
        private GamePhase _currentPhase = GamePhase.Home;
        private bool _pauseHiddenByModal;

        public int SelectedMissionIndex => _selectedMissionIdx;
        public bool HomeVisible => _homePanel != null && _homePanel.activeSelf;
        public void DebugSelectMode(bool large) => SetMapModeTab(large);
        public void DebugSelectMission(int idx) { if (idx >= 0 && idx < 4) SelectMission(idx); }
        public void DebugShowSettings(bool open) => ShowSettings(open);
        public void DebugShowHelp(bool open) => ShowHelp(open);
        public bool HelpOpen => _helpPanel != null && _helpPanel.activeSelf;
        public bool PauseOpen => _pausePanel != null && _pausePanel.activeSelf;
        public int ActiveModalCount
        {
            get
            {
                int n = 0;
                if (SettingsOpen) n++;
                if (HelpOpen) n++;
                if (PauseOpen) n++;
                return n;
            }
        }
        public bool TutorialVisible => _tutorialCard != null && _tutorialCard.activeSelf;
        public void DebugStartExploration() => OnStartExploration?.Invoke();
        /// <summary>Syncs the title tab/panel visuals to the map actually loaded (without firing OnMapModeChanged).</summary>
        public void SyncMapMode(bool large) { _largeMapMode = large; UpdateModeUI(); }

        private Font _font;
        // Polished 9-sliced UI sprites (generated rounded panels, circular frames, glows, icons)
        private Sprite _sprRound, _sprSmall, _sprPill, _sprCircle, _sprRing, _sprGlow, _sprFade;
        private Sprite IcAnchor, IcCompass, IcRadar, IcGear, IcSun, IcFog, IcStorm, IcMap, IcMission;
        private Canvas _canvas;
        private RectTransform _canvasRect;

        // Screen groups
        private GameObject _titlePanel;
        private GameObject _hudPanel;
        private GameObject _pausePanel;
        private GameObject _endPanel;

        // Title controls
        private int _selectedMissionIdx = 0;
        private bool _largeMapMode = true;
        private Text _subText;
        private Text _bigFeatureText;
        private GameObject _smallPanel;
        private GameObject _bigPanel;
        private Image _tabBigImg, _tabSmallImg, _tabIcon;
        private readonly List<Image> _modeCardBgs = new List<Image>();
        private readonly List<Image> _previewWeatherBgs = new List<Image>();
        public bool LargeMapSelected => _largeMapMode;

        // HUD dynamic elements
        private Text _missionLabelText;
        private Text _phaseText;
        private Text _rescuedCountText;
        private Text _timerText;
        private Text _compassHdgText;
        private Text _speedText;
        private Text _throttleLabelText;
        private RectTransform _throttleFill;
        private RectTransform _rudderNeedle;
        private RectTransform _hullFill;
        private Image _hullFillImg;
        private Text _hullPctText;
        private Text _depthText;
        private Text _waveText;
        private Text _onboardText;
        private Text _camBtnText;
        private Image _lightBtnImg;
        private Image _audioBtnImg;
        private readonly List<Image> _hudWeatherImgs = new List<Image>();

        // Radio & winch
        private GameObject _winchBox;
        private Text _winchTitle;
        private RectTransform _winchFill;
        private GameObject _radioBox;
        private Text _radioText;
        private Image _damageFlash;
        private Image _lightningFlash;

        // Radar
        private const int RADAR_RES = 160;
        private Texture2D _radarTex;
        private Color32[] _radarBase;
        private Color32[] _radarPixels;
        private Text _radarDistText;
        private float _radarSweepAngle;

        // Inclinometer
        private const int INCL_RES = 96;
        private Texture2D _inclTex;
        private Color32[] _inclPixels;
        private Text _inclRollText;
        private Text _inclPitchText;

        // 3D Markers
        private RectTransform _markerRoot;
        private readonly List<MarkerUI> _markers = new List<MarkerUI>();

        // Pause / End
        private Image _qualHighImg, _qualBalImg;
        private Text _endBadge, _endTitle, _endSub, _endTime, _endHull, _endRescued, _endBest;
        private GameObject _btnNextMission;

        private class MarkerUI
        {
            public RectTransform Rect;
            public Image Bg;
            public Text Label;
        }

        private static readonly Color ColGlass = new Color(0.04f, 0.08f, 0.13f, 0.72f);
        private static readonly Color ColGlassStrong = new Color(0.03f, 0.07f, 0.11f, 0.88f);
        private static readonly Color ColOrange = new Color(0.96f, 0.42f, 0.16f, 1f);
        private static readonly Color ColAmber = new Color(1.0f, 0.71f, 0.27f, 1f);
        private static readonly Color ColCyan = new Color(0.34f, 0.84f, 0.90f, 1f);
        private static readonly Color ColGreen = new Color(0.26f, 0.88f, 0.58f, 1f);
        private static readonly Color ColRed = new Color(1.0f, 0.30f, 0.33f, 1f);
        private static readonly Color ColText = new Color(0.93f, 0.96f, 0.98f, 1f);
        private static readonly Color ColMuted = new Color(0.75f, 0.82f, 0.88f, 0.82f);

        public void BuildUI()
        {
            LoadUiSprites();
            _font = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "Noto Sans TC", "PingFang TC", "Arial" }, 24);
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Ensure EventSystem using New Input System UI Module
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            var canvasGo = new GameObject("StormwatchCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            _canvasRect = canvasGo.GetComponent<RectTransform>();

            // Screen overlays (lightning / damage flash)
            _lightningFlash = MakePanel("LightningFlash", _canvasRect, new Color(0.84f, 0.90f, 1f, 0f)).GetComponent<Image>();
            StretchFull(_lightningFlash.rectTransform);
            _lightningFlash.raycastTarget = false;

            _damageFlash = MakePanel("DamageFlash", _canvasRect, new Color(1f, 0.16f, 0.12f, 0f)).GetComponent<Image>();
            StretchFull(_damageFlash.rectTransform);
            _damageFlash.raycastTarget = false;

            BuildMarkerLayer();
            BuildHomeScreen();
            BuildSettingsModal();
            BuildHelpModal();
            BuildHud();
            BuildHudGuides();
            BuildTitleScreen();
            BuildPauseModal();
            BuildEndModal();
            AddPanelPop(_hudPanel, 0.26f, 1f, 0f);
            InitRadarAndInclinometer();

            GameSettings.Load();
            RefreshSettingsUI();
            SetActivePhase(GamePhase.Home, WeatherId.Dawn);
        }

        private void BuildHomeScreen()
        {
            _homePanel = MakePanel("HomeScreen", _canvasRect, new Color(0.018f, 0.045f, 0.075f, 0.94f));
            StretchFull(_homePanel.GetComponent<RectTransform>());
            AddPanelPop(_homePanel, 0.35f, 1f, 0f);
            var hrt = _homePanel.GetComponent<RectTransform>();

            // Full-width accent bars (anchored to both edges so every aspect ratio fills cleanly)
            var topBar = MakePanel("HomeTopBar", hrt, new Color(0.96f, 0.42f, 0.16f, 0.88f));
            var tbRt = topBar.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(0f, 1f); tbRt.anchorMax = new Vector2(1f, 1f); tbRt.pivot = new Vector2(0.5f, 1f);
            tbRt.anchoredPosition = Vector2.zero; tbRt.sizeDelta = new Vector2(0f, 5f);
            topBar.GetComponent<Image>().raycastTarget = false;
            var botBar = MakePanel("HomeBotBar", hrt, new Color(0.34f, 0.84f, 0.90f, 0.55f));
            var bbRt = botBar.GetComponent<RectTransform>();
            bbRt.anchorMin = new Vector2(0f, 0f); bbRt.anchorMax = new Vector2(1f, 0f); bbRt.pivot = new Vector2(0.5f, 0f);
            bbRt.anchoredPosition = Vector2.zero; bbRt.sizeDelta = new Vector2(0f, 4f);
            botBar.GetComponent<Image>().raycastTarget = false;

            // Ambient ocean glow deco (top-left sunrise, bottom-right cyan)
            var glowO = MakePanel("HomeGlowO", hrt, new Color(0.96f, 0.42f, 0.16f, 0.22f));
            glowO.GetComponent<Image>().sprite = _sprGlow;
            glowO.GetComponent<Image>().raycastTarget = false;
            SetBox(glowO.GetComponent<RectTransform>(), -200, 90, 780, 780);
            var glowC = MakePanel("HomeGlowC", hrt, new Color(0.20f, 0.62f, 0.78f, 0.20f));
            glowC.GetComponent<Image>().sprite = _sprGlow;
            glowC.GetComponent<Image>().raycastTarget = false;
            var gcr = glowC.GetComponent<RectTransform>();
            gcr.anchorMin = new Vector2(1f, 0f); gcr.anchorMax = new Vector2(1f, 0f); gcr.pivot = new Vector2(1f, 0f);
            gcr.anchoredPosition = new Vector2(170f, -130f); gcr.sizeDelta = new Vector2(840f, 840f);

            const float CW = 740f, CH = 566f;
            var card = MakeCard("HomeCard", hrt, new Color(0.035f, 0.075f, 0.12f, 0.93f), _sprRound, new Color(0.75f, 0.87f, 0.95f, 0.38f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f);
            crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(CW, CH);
            AddPanelPop(card, 0.40f, 0.92f, -24f);
            var stripe = MakePanel("HomeStripe", crt, new Color(0.96f, 0.42f, 0.16f, 0.95f));
            stripe.GetComponent<Image>().raycastTarget = false;
            SetBox(stripe.GetComponent<RectTransform>(), 0, 0, CW, 4);
            var anchorBadge = MakePanel("HomeAnchorBadge", crt, new Color(0.96f, 0.42f, 0.16f, 0.16f));
            anchorBadge.GetComponent<Image>().sprite = _sprCircle;
            anchorBadge.GetComponent<Image>().raycastTarget = false;
            SetBox(anchorBadge.GetComponent<RectTransform>(), 628, -18, 84, 84);
            AddIcon(anchorBadge.GetComponent<RectTransform>(), IcAnchor, 12, -12, 60, new Color(1f, 0.78f, 0.42f, 1f));

            var eyebrow = MakeText("HomeEyebrow", crt, "●  NORTH SEA SEARCH & RESCUE · 海巡搜救與大航海探索", 13, FontStyle.Bold, ColAmber, TextAnchor.MiddleCenter);
            SetBox(eyebrow.rectTransform, 30, -108, 590, 22);
            var title = MakeText("HomeTitle", crt, "破浪救援", 58, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
            SetBox(title.rectTransform, 30, -128, 680, 76);
            var sub = MakeText("HomeSub", crt, "STORMWATCH SAR  ·  UNITY 6 URP 擬真海洋模擬", 13, FontStyle.Normal, ColCyan, TextAnchor.MiddleCenter);
            SetBox(sub.rectTransform, 30, -204, 680, 22);

            var desc = MakeText("HomeDesc", crt, "駕駛海巡搜救艇 104，於 7.2 公里開放群島海圖上自由探索 100 個探索點，\n或在經典小地圖中執行限時搜救任務。探索點包括沉船、廢棄鑽油平台、\n古塔遺跡、高腳漁屋、科研浮標、漂流打撈箱與失事水上飛機。", 14, FontStyle.Normal, ColMuted, TextAnchor.UpperCenter);
            SetBox(desc.rectTransform, 30, -234, 680, 78);

            var btnExplore = MakeButton("HomeExplore", crt, "開始探索  ·  大航海圖", 22, new Color(0.90f, 0.31f, 0.09f, 1f), () => OnHomeExplore?.Invoke());
            AddIcon(btnExplore.GetComponent<RectTransform>(), IcMap, 24, -15, 28, new Color(1f, 0.94f, 0.86f, 0.95f));
            SetBox(btnExplore.GetComponent<RectTransform>(), 170, -326, 400, 58);
            var btnMissions = MakeButton("HomeMissions", crt, "小地圖任務  ·  搜救關卡", 18, new Color(0.10f, 0.26f, 0.38f, 0.95f), () => OnHomeMissions?.Invoke());
            AddIcon(btnMissions.GetComponent<RectTransform>(), IcMission, 24, -12, 24, new Color(0.80f, 0.92f, 1f, 0.95f));
            SetBox(btnMissions.GetComponent<RectTransform>(), 170, -394, 400, 48);
            var btnSettings = MakeButton("HomeSettings", crt, "畫質設定", 15, ColGlass, () => ShowSettings(true));
            AddIcon(btnSettings.GetComponent<RectTransform>(), IcGear, 12, -11, 20, new Color(0.85f, 0.92f, 0.98f, 0.95f));
            SetBox(btnSettings.GetComponent<RectTransform>(), 170, -452, 126, 44);
            var btnHelp = MakeButton("HomeHelp", crt, "操作說明", 15, new Color(0.10f, 0.28f, 0.40f, 0.92f), () => ShowHelp(true));
            SetBox(btnHelp.GetComponent<RectTransform>(), 302, -452, 126, 44);
            var btnQuit = MakeButton("HomeQuit", crt, "離開遊戲", 15, new Color(1f, 1f, 1f, 0.08f), () => OnHomeQuit?.Invoke());
            SetBox(btnQuit.GetComponent<RectTransform>(), 434, -452, 136, 44);

            _homeStatusText = MakeText("HomeStatus", crt, "W/S 油門 · A/D 舵 · Shift 全速 · C 視角 · F 探照燈 · Q/E 轉燈 · 1/2/3 海象 · Esc 暫停", 12, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetBox(_homeStatusText.rectTransform, 30, -504, 680, 22);
            var ver = MakeText("HomeVer", crt, "7.2 km 開放海圖  ·  129 座島嶼  ·  100 個探索點  ·  9 點浮力物理  ·  動態海面反射", 11, FontStyle.Bold, ColAmber, TextAnchor.MiddleCenter);
            SetBox(ver.rectTransform, 30, -532, 680, 22);
        }

        private void BuildSettingsModal()
        {
            _settingsPanel = MakePanel("SettingsOverlay", _canvasRect, new Color(0.01f, 0.03f, 0.055f, 0.80f));
            StretchFull(_settingsPanel.GetComponent<RectTransform>());
            AddPanelPop(_settingsPanel, 0.22f, 1f, 0f);
            var card = MakeCard("SettingsCard", _settingsPanel.GetComponent<RectTransform>(), ColGlassStrong, _sprRound, new Color(0.75f, 0.87f, 0.95f, 0.45f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(664f, 660f);
            AddPanelPop(card, 0.26f, 0.90f, -12f);

            var h = MakeText("SetTitle", crt, "畫質與音效設定", 28, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
            SetBox(h.rectTransform, 20, -16, 624, 38);
            AddIcon(crt, IcGear, 452, -20, 28, new Color(1f, 0.74f, 0.36f, 1f));
            var sub = MakeText("SetSub", crt, "點選右側數值即可即時切換並自動儲存；下方說明每個選項的實際差別。", 11, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetBox(sub.rectTransform, 20, -54, 624, 20);

            float y = -86f;
            _setQualityText = MakeSettingRow(crt, y, "畫質預設", "低／中／高／超高：同步調整陰影距離、反射解析度與後處理", () => { GameSettings.QualityPreset = (GameSettings.QualityPreset + 1) % 4; CommitSettings(); }, out _setQualityImg); y -= 56f;
            _setWaterText = MakeSettingRow(crt, y, "真實水面反射", "即時鏡像倒映船隻、島嶼、燈塔與天空；關閉可提升 FPS", () => { GameSettings.WaterReflection = !GameSettings.WaterReflection; CommitSettings(); }, out _setWaterImg); y -= 56f;
            _setPostText = MakeSettingRow(crt, y, "高畫質後處理", "Bloom 光暈、電影調色、暗角與高品質抗鋸齒 (SMAA)", () => { GameSettings.HighQualityPost = !GameSettings.HighQualityPost; CommitSettings(); }, out _setPostImg); y -= 56f;
            _setViewText = MakeSettingRow(crt, y, "可視距離", "相機最遠視距與島嶼／樹林繪製距離（近 3.6 / 中 5.6 / 遠 7.8 km）", () => { GameSettings.ViewDistance = (GameSettings.ViewDistance + 1) % 3; CommitSettings(); }); y -= 56f;
            _setFpsText = MakeSettingRow(crt, y, "畫面更新率", "每秒最多繪製幀數上限：60 FPS / 120 FPS / 無限制", () => { GameSettings.FpsLimit = (GameSettings.FpsLimit + 1) % 3; CommitSettings(); }); y -= 56f;
            _setFoliageText = MakeSettingRow(crt, y, "森林密度", "大航海圖樹木、灌木與草地數量：稀疏 7,700／標準 14,000／茂密 20,300 棵", () => { GameSettings.FoliagePreset = (GameSettings.FoliagePreset + 1) % 3; CommitSettings(); }); y -= 56f;
            _setAudioText = MakeSettingRow(crt, y, "音效音量", "主音量：靜音／50%／75%／100%／130%（引擎、海浪、風雨、霧笛與按鈕音效）", () => { GameSettings.AudioPreset = (GameSettings.AudioPreset + 1) % 5; CommitSettings(); }, out _setAudioImg); y -= 64f;

            var sumBg = MakePanel("SetSummaryBg", crt, new Color(0.06f, 0.12f, 0.18f, 0.94f)).GetComponent<RectTransform>();
            Round(sumBg.gameObject, _sprSmall, _sprSmall);
            SetBox(sumBg, 32, y, 600, 68);
            _setSummaryText = MakeText("SetSummary", sumBg, "", 11, FontStyle.Normal, ColCyan, TextAnchor.MiddleLeft);
            SetBox(_setSummaryText.rectTransform, 14, -6, 572, 56);

            var close = MakeButton("SetClose", crt, "完成並返回", 17, new Color(0.90f, 0.31f, 0.09f, 1f), () =>
            {
                GameSettings.Save();
                ShowSettings(false);
                OnSettingsChanged?.Invoke();
            });
            SetBox(close.GetComponent<RectTransform>(), 202, -592, 260, 44);
            _settingsPanel.SetActive(false);
        }

        /// <summary>Full controls & gameplay guide modal (accessible from Home, HUD "?" and Pause).</summary>
        private void BuildHelpModal()
        {
            _helpPanel = MakePanel("HelpOverlay", _canvasRect, new Color(0.01f, 0.03f, 0.055f, 0.82f));
            StretchFull(_helpPanel.GetComponent<RectTransform>());
            AddPanelPop(_helpPanel, 0.22f, 1f, 0f);
            var card = MakeCard("HelpCard", _helpPanel.GetComponent<RectTransform>(), ColGlassStrong, _sprRound, new Color(0.75f, 0.87f, 0.95f, 0.45f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(720f, 620f);
            AddPanelPop(card, 0.26f, 0.90f, -12f);

            var h = MakeText("HelpTitle", crt, "操作說明與玩法指南", 26, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
            SetBox(h.rectTransform, 20, -16, 680, 36);
            var sub = MakeText("HelpSub", crt, "第一次玩？跟住下面步驟就可以出海航行與探索。", 12, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetBox(sub.rectTransform, 20, -52, 680, 20);

            var leftBg = MakePanel("HelpLeftBg", crt, new Color(0.06f, 0.12f, 0.18f, 0.85f)).GetComponent<RectTransform>();
            Round(leftBg.gameObject, _sprSmall, _sprSmall);
            SetBox(leftBg, 28, -84, 326, 408);
            var rightBg = MakePanel("HelpRightBg", crt, new Color(0.06f, 0.12f, 0.18f, 0.85f)).GetComponent<RectTransform>();
            Round(rightBg.gameObject, _sprSmall, _sprSmall);
            SetBox(rightBg, 366, -84, 326, 408);

            var lTitle = MakeText("HelpLTitle", leftBg, "⌨  按鍵操作", 16, FontStyle.Bold, ColAmber, TextAnchor.MiddleLeft);
            SetBox(lTitle.rectTransform, 16, -10, 294, 26);
            var keys = MakeText("HelpKeys", leftBg,
                "W / S　　　前進油門 / 後退\nA / D　　　左轉舵 / 右轉舵\nShift　　　緊急全速（增壓）\nC　　　　　切換視角（也可按右上角視角按鈕）\n　　　　　　追尾視角 → 艦橋視角(第一人稱) →\n　　　　　　電影視角 → 俯視視角\nF　　　　　開關探照燈\nQ / E　　　左右轉動探照燈\nH　　　　　鳴笛霧笛\n1 / 2 / 3　破曉 / 濃霧 / 暴雨夜(午夜)\n滑鼠拖曳　 環視鏡頭（滾輪縮放）\nR　　　　　重新開始目前任務\nEsc / P　　暫停 / 返回",
                13, FontStyle.Normal, ColText, TextAnchor.UpperLeft);
            keys.lineSpacing = 1.18f;
            SetBox(keys.rectTransform, 16, -44, 296, 350);

            var rTitle = MakeText("HelpRTitle", rightBg, "🧭  玩法步驟", 16, FontStyle.Bold, ColAmber, TextAnchor.MiddleLeft);
            SetBox(rTitle.rectTransform, 16, -10, 294, 26);
            var steps = MakeText("HelpSteps", rightBg,
                "【大航海圖 · 自由探索】\n1. 按住 W 出海，A / D 轉向。\n2. 望向海面橙色光柱，或看左下雷達上的橙色光點，駛近探索點。\n3. 停留圈內約 1 秒即可「發現探索點」，無線電會報告詳情。\n4. 頂部導引列顯示下一個探索點名稱、距離與方向。\n5. 共 100 個探索點，可隨時按 1 / 2 / 3 換海象。\n\n【小地圖 · 搜救任務】\n1. 在標題畫面選任務卡，按「出航執行任務」。\n2. 駛近救生筏並停留，進度條完成即救起。\n3. 全部救起後，依綠色光柱返港靠泊。\n4. 留意左上計時與左下船體完整度。",
                12, FontStyle.Normal, ColText, TextAnchor.UpperLeft);
            steps.lineSpacing = 1.14f;
            SetBox(steps.rectTransform, 16, -42, 296, 356);

            var tip = MakeText("HelpTip", crt, "提示：撞到島嶼、礁石、浮標或鑽油平台會扣船體；船體歸零會任務失敗（可按「再次挑戰」或 R 重來）。\n音效：引擎聲隨油門高低變化，海風、雨聲、雷聲、霧笛、無線電與按鈕點擊聲會伴隨操作出現。", 11, FontStyle.Normal, ColCyan, TextAnchor.MiddleLeft);
            SetBox(tip.rectTransform, 34, -500, 656, 44);

            var ok = MakeButton("HelpClose", crt, "知道了，開始航行！", 17, new Color(0.90f, 0.31f, 0.09f, 1f), () => ShowHelp(false));
            SetBox(ok.GetComponent<RectTransform>(), 220, -556, 280, 44);
            _helpPanel.SetActive(false);
        }

        /// <summary>Ensures only one modal (Pause / Settings / Help) is visible at any time.</summary>
        private void EnterModal(GameObject modal)
        {
            if (modal == null) return;
            if (_helpPanel != null && _helpPanel != modal) _helpPanel.SetActive(false);
            if (_settingsPanel != null && _settingsPanel != modal) _settingsPanel.SetActive(false);
            if (_currentPhase == GamePhase.Paused && _pausePanel != null && _pausePanel.activeSelf)
            {
                _pausePanel.SetActive(false);
                _pauseHiddenByModal = true;
            }
            modal.SetActive(true);
        }

        private void LeaveModal(GameObject modal)
        {
            if (modal != null) modal.SetActive(false);
            bool anyOpen = (_settingsPanel != null && _settingsPanel.activeSelf) || (_helpPanel != null && _helpPanel.activeSelf);
            if (!anyOpen && _pauseHiddenByModal)
            {
                _pauseHiddenByModal = false;
                if (_currentPhase == GamePhase.Paused && _pausePanel != null) _pausePanel.SetActive(true);
            }
        }

        public void ShowHelp(bool open)
        {
            if (_helpPanel == null) return;
            if (open)
            {
                EnterModal(_helpPanel);
                OnHelpOpened?.Invoke();
            }
            else LeaveModal(_helpPanel);
        }

        /// <summary>HUD guidance bar (nearest objective + direction), tutorial card and damage toast.</summary>
        private void BuildHudGuides()
        {
            var hrt = _hudPanel.GetComponent<RectTransform>();

            // Objective guidance bar under compass
            _guideCard = MakeCard("GuideCard", hrt, new Color(0.04f, 0.09f, 0.15f, 0.84f), _sprRound, new Color(1f, 0.70f, 0.28f, 0.45f));
            var grt = _guideCard.GetComponent<RectTransform>();
            grt.anchorMin = new Vector2(0.5f, 1f); grt.anchorMax = new Vector2(0.5f, 1f); grt.pivot = new Vector2(0.5f, 1f);
            grt.anchoredPosition = new Vector2(0f, -68f);
            grt.sizeDelta = new Vector2(600f, 48f);
            AddPanelPop(_guideCard, 0.28f, 0.94f, 16f);
            _guideText = MakeText("GuideTxt", grt, "", 13, FontStyle.Bold, ColAmber, TextAnchor.MiddleCenter);
            SetBox(_guideText.rectTransform, 14, -5, 572, 22);
            _guideSubText = MakeText("GuideSub", grt, "", 11, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetBox(_guideSubText.rectTransform, 14, -25, 572, 18);

            // First-time tutorial banner
            _tutorialCard = MakeCard("TutorialCard", hrt, new Color(0.05f, 0.12f, 0.19f, 0.92f), _sprRound, new Color(0.34f, 0.84f, 0.90f, 0.65f));
            var trt = _tutorialCard.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.5f, 0f); trt.anchorMax = new Vector2(0.5f, 0f); trt.pivot = new Vector2(0.5f, 0f);
            trt.anchoredPosition = new Vector2(-92f, 122f);
            trt.sizeDelta = new Vector2(656f, 74f);
            AddPanelPop(_tutorialCard, 0.30f, 0.94f, -18f);
            var tut = MakeText("TutorialTxt", trt,
                "🚤 出海操作：按住 W 前進 ｜ A / D 轉向 ｜ Shift 全速 ｜ C 切換視角 ｜ 1 / 2 / 3 換海象\n跟著海面橙色光柱或雷達橙點航行，靠近探索點即可發現；按右上「說明 ?」看完整教學",
                12, FontStyle.Normal, ColText, TextAnchor.MiddleCenter);
            SetBox(tut.rectTransform, 16, -8, 624, 58);
            _tutorialCard.SetActive(false);

            // Damage / warning toast
            _toastCard = MakeCard("ToastCard", hrt, new Color(0.34f, 0.08f, 0.06f, 0.92f), _sprRound, new Color(1f, 0.4f, 0.3f, 0.8f));
            var ttrt = _toastCard.GetComponent<RectTransform>();
            ttrt.anchorMin = new Vector2(0.5f, 1f); ttrt.anchorMax = new Vector2(0.5f, 1f); ttrt.pivot = new Vector2(0.5f, 1f);
            ttrt.anchoredPosition = new Vector2(0f, -182f);
            ttrt.sizeDelta = new Vector2(560f, 38f);
            _toastText = MakeText("ToastTxt", ttrt, "", 13, FontStyle.Bold, new Color(1f, 0.92f, 0.86f, 1f), TextAnchor.MiddleCenter);
            StretchFull(_toastText.rectTransform);
            _toastCard.SetActive(false);
        }

        /// <summary>Shows the first-time sailing tutorial banner for a few seconds.</summary>
        public void ShowTutorial(float seconds = 10f, bool force = false)
        {
            if (_tutorialCard == null) return;
            if (_tutorialShownOnce && !force) return;
            _tutorialTimer = seconds;
            _tutorialShownOnce = true;
            _tutorialCard.SetActive(true);
        }

        /// <summary>Called by the R hotkey to restart the current mission.</summary>
        public void RestartRequested() => OnRestartMission?.Invoke();

        public void ShowToast(string msg, float seconds = 3.6f)
        {
            if (_toastCard == null || _toastText == null) return;
            _toastText.text = msg;
            _toastTimer = seconds;
            _toastCard.SetActive(true);
        }

        private Text MakeSettingRow(RectTransform crt, float y, string label, string desc, Action onClick, out Image btnImg)
        {
            var lbl = MakeText("L_" + label, crt, label, 15, FontStyle.Bold, ColText, TextAnchor.MiddleLeft);
            SetBox(lbl.rectTransform, 36, y, 270, 22);
            if (!string.IsNullOrEmpty(desc))
            {
                var d = MakeText("D_" + label, crt, desc, 11, FontStyle.Normal, ColMuted, TextAnchor.UpperLeft);
                SetBox(d.rectTransform, 36, y - 23, 276, 32);
            }
            var btn = MakeButton("B_" + label, crt, "", 15, new Color(0.10f, 0.24f, 0.34f, 0.92f), onClick);
            SetBox(btn.GetComponent<RectTransform>(), 322, y - 5, 306, 40);
            btnImg = btn.GetComponent<Image>();
            var val = MakeText("V_" + label, btn.GetComponent<RectTransform>(), "", 15, FontStyle.Bold, ColAmber, TextAnchor.MiddleCenter);
            StretchFull(val.rectTransform);
            return val;
        }

        private Text MakeSettingRow(RectTransform crt, float y, string label, string desc, Action onClick)
        {
            return MakeSettingRow(crt, y, label, desc, onClick, out _);
        }

        private Text MakeSettingRow(RectTransform crt, float y, string label, Action onClick)
        {
            return MakeSettingRow(crt, y, label, "", onClick, out _);
        }

        private void CommitSettings()
        {
            GameSettings.Save();
            RefreshSettingsUI();
            OnSettingsChanged?.Invoke();
        }

        public void RefreshSettingsUI()
        {
            if (_setQualityText != null) _setQualityText.text = GameSettings.QualityLabel + "  ▸";
            if (_setWaterText != null) _setWaterText.text = GameSettings.WaterReflection ? "開啟  ▸" : "關閉  ▸";
            if (_setPostText != null) _setPostText.text = GameSettings.HighQualityPost ? "開啟  ▸" : "關閉  ▸";
            if (_setViewText != null) _setViewText.text = GameSettings.ViewDistLabel + "  ▸";
            if (_setFpsText != null) _setFpsText.text = GameSettings.FpsLabel + "  ▸";
            if (_setFoliageText != null) _setFoliageText.text = GameSettings.FoliageLabel + "  ▸";
            if (_setAudioText != null) _setAudioText.text = GameSettings.AudioLabel + "  ▸";
            if (_setWaterImg != null) _setWaterImg.color = GameSettings.WaterReflection ? new Color(0.16f, 0.48f, 0.34f, 0.95f) : new Color(0.24f, 0.20f, 0.20f, 0.9f);
            if (_setPostImg != null) _setPostImg.color = GameSettings.HighQualityPost ? new Color(0.16f, 0.48f, 0.34f, 0.95f) : new Color(0.24f, 0.20f, 0.20f, 0.9f);
            if (_setQualityImg != null) _setQualityImg.color = new Color(0.12f, 0.30f, 0.46f, 0.95f);
            if (_setAudioImg != null) _setAudioImg.color = new Color(0.12f, 0.30f, 0.46f, 0.95f);
            if (_setSummaryText != null)
            {
                int q = Mathf.Clamp(GameSettings.QualityPreset, 0, 3);
                int[] shadows = { 110, 160, 210, 280 };
                bool refl = GameSettings.WaterReflection && q >= 1;
                int reflPct = q >= 3 ? 78 : (q == 2 ? 65 : 48);
                bool post = GameSettings.HighQualityPost && q >= 1;
                string[] fd = { "3.6 km", "5.6 km", "7.8 km" };
                string[] trees = { "7,700", "14,000", "20,300" };
                _setSummaryText.text = $"目前實際套用效果（畫質「{GameSettings.QualityLabel}」／音量 {GameSettings.AudioLabel}）\n陰影距離 {shadows[q]}m ｜ 水面反射 {(refl ? $"開啟 {reflPct}%" : "關閉")} ｜ 後處理 {(post ? "開啟" : "關閉")} ｜ 視距 {fd[Mathf.Clamp(GameSettings.ViewDistance, 0, 2)]} ｜ 更新率上限 {GameSettings.FpsLabel} ｜ 森林 {GameSettings.FoliageLabel}（{trees[Mathf.Clamp(GameSettings.FoliagePreset, 0, 2)]} 棵）";
            }
        }

        public void ShowSettings(bool open)
        {
            if (_settingsPanel == null) return;
            if (open)
            {
                EnterModal(_settingsPanel);
                RefreshSettingsUI();
            }
            else LeaveModal(_settingsPanel);
        }

        public void SetHomeStatus(string text)
        {
            if (_homeStatusText != null) _homeStatusText.text = text;
        }

        public bool SettingsOpen => _settingsPanel != null && _settingsPanel.activeSelf;
        public bool ToastVisible => _toastCard != null && _toastCard.activeSelf;
        public string LastToast => _toastText != null ? _toastText.text : "";
        public bool TitleVisible => _titlePanel != null && _titlePanel.activeSelf;
        public bool EndVisible => _endPanel != null && _endPanel.activeSelf;

        /// <summary>Finds a UI button by GameObject name and invokes its real Button.onClick event (used by the self-play test).</summary>
        public bool ClickButton(string buttonName)
        {
            if (_canvas == null) return false;
            var btns = _canvas.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i] != null && btns[i].gameObject.name == buttonName)
                {
                    if (!btns[i].gameObject.activeInHierarchy) return false;
                    btns[i].onClick.Invoke();
                    return true;
                }
            }
            return false;
        }

        public bool ButtonExists(string buttonName)
        {
            if (_canvas == null) return false;
            var btns = _canvas.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < btns.Length; i++)
                if (btns[i] != null && btns[i].gameObject.name == buttonName) return true;
            return false;
        }

        private void BuildMarkerLayer()
        {
            var go = new GameObject("WorldMarkers", typeof(RectTransform));
            go.transform.SetParent(_canvasRect, false);
            _markerRoot = go.GetComponent<RectTransform>();
            StretchFull(_markerRoot);

            for (int i = 0; i < 6; i++)
            {
                var p = MakeCard("Marker_" + i, _markerRoot, new Color(0.04f, 0.08f, 0.13f, 0.82f), _sprSmall, new Color(0.8f, 0.9f, 1f, 0.25f));
                p.GetComponent<Image>().raycastTarget = false;
                var rt = p.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(216f, 26f);
                var lbl = MakeText("Lbl", rt, "", 11, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
                StretchFull(lbl.rectTransform);
                p.SetActive(false);
                _markers.Add(new MarkerUI { Rect = rt, Bg = p.GetComponent<Image>(), Label = lbl });
            }
        }

        private void BuildTitleScreen()
        {
            _titlePanel = MakePanel("TitleOverlay", _canvasRect, new Color(0.02f, 0.06f, 0.10f, 0.14f));
            StretchFull(_titlePanel.GetComponent<RectTransform>());
            AddPanelPop(_titlePanel, 0.28f, 1f, 0f);

            const float CW = 624f, CH = 528f;
            var card = MakeCard("TitleCard", _titlePanel.GetComponent<RectTransform>(), new Color(0.03f, 0.07f, 0.12f, 0.84f), _sprRound, new Color(0.75f, 0.87f, 0.95f, 0.34f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0f, 0f);
            crt.anchorMax = new Vector2(0f, 0f);
            crt.pivot = new Vector2(0f, 0f);
            crt.anchoredPosition = new Vector2(24f, 18f);
            crt.sizeDelta = new Vector2(CW, CH);
            var tAccent = MakePanel("TitleAccent", crt, new Color(0.96f, 0.42f, 0.16f, 0.95f));
            tAccent.GetComponent<Image>().raycastTarget = false;
            SetBox(tAccent.GetComponent<RectTransform>(), 0, 0, CW, 4);
            AddPanelPop(card, 0.34f, 0.95f, -22f);

            var homeBtn = MakeButton("TitleHomeBtn", crt, "← 主選單", 12, ColGlass, () => OnReturnTitle?.Invoke());
            SetBox(homeBtn.GetComponent<RectTransform>(), 488, -12, 112, 26);

            var eyebrow = MakeText("Eyebrow", crt, "●  NORTH SEA SEARCH & RESCUE · Unity 6 URP 擬真搜救與探索", 11, FontStyle.Bold, ColAmber, TextAnchor.MiddleLeft);
            SetBox(eyebrow.rectTransform, 26, -12, 452, 18);

            var title = MakeText("Title", crt, "破浪救援", 44, FontStyle.Bold, ColText, TextAnchor.MiddleLeft);
            SetBox(title.rectTransform, 26, -32, 520, 54);

            // Mode selector tabs (big exploration chart vs small mission map) — no icon overlapping the labels
            var tabBig = MakeButton("TabBigMap", crt, "大地圖探索", 14, new Color(0.96f, 0.42f, 0.16f, 0.58f), () => SetMapModeTab(true));
            SetBox(tabBig.GetComponent<RectTransform>(), 26, -94, 160, 30);
            _tabBigImg = tabBig.GetComponent<Image>();
            var tabSmall = MakeButton("TabSmallMap", crt, "小地圖任務", 14, ColGlass, () => SetMapModeTab(false));
            SetBox(tabSmall.GetComponent<RectTransform>(), 194, -94, 160, 30);
            _tabSmallImg = tabSmall.GetComponent<Image>();

            _subText = MakeText("Sub", crt, "", 13, FontStyle.Normal, ColMuted, TextAnchor.UpperLeft);
            SetBox(_subText.rectTransform, 26, -130, 572, 40);

            // ----- Big exploration panel -----
            _bigPanel = new GameObject("BigMapPanel", typeof(RectTransform));
            _bigPanel.transform.SetParent(crt, false);
            var bprt = _bigPanel.GetComponent<RectTransform>();
            SetBox(bprt, 0, 0, 10, 10);
            _bigFeatureText = MakeText("BigFeatures", bprt,
                "◆ 7.2 公里開放群島海圖：129 座島嶼、海峽、礁區與港灣，可自由航行探索\n◆ 100 個探索點：沉船、廢棄鑽油平台、古塔遺跡、高腳漁屋、科研浮標、漂流打撈箱、失事水上飛機\n◆ 即時雷達、世界標記與無線電廣播：靠近探索點即可完成探索\n◆ 三種海象（破曉／濃霧／暴雨夜）、真實浮力物理與動態尾流",
                13, FontStyle.Normal, ColText, TextAnchor.UpperLeft);
            SetBox(_bigFeatureText.rectTransform, 30, -174, 566, 150);
            var expBtn = MakeButton("BtnExplore", bprt, "開始探索航行", 19, new Color(0.90f, 0.31f, 0.09f, 1f), () => OnStartExploration?.Invoke());
            SetBox(expBtn.GetComponent<RectTransform>(), 26, -338, 280, 46);

            // ----- Small mission panel -----
            _smallPanel = new GameObject("SmallMapPanel", typeof(RectTransform));
            _smallPanel.transform.SetParent(crt, false);
            var sprt = _smallPanel.GetComponent<RectTransform>();
            SetBox(sprt, 0, 0, 10, 10);
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var m = GameConstants.Missions[i];
                float col = i % 2;
                float row = i / 2;
                var btnGo = MakeButton("MissionBtn_" + i, sprt, "", 12, i == 0 ? new Color(0.95f, 0.42f, 0.16f, 0.34f) : new Color(0.08f, 0.14f, 0.21f, 0.72f), () => SelectMission(idx));
                var brt = btnGo.GetComponent<RectTransform>();
                SetBox(brt, 26 + col * 288, -174 - row * 86, 274, 78);
                AddOutline(btnGo, i == 0 ? ColOrange : new Color(0.75f, 0.87f, 0.95f, 0.18f));
                _modeCardBgs.Add(btnGo.GetComponent<Image>());

                var tag = MakeText("Tag", brt, m.Code, 10, FontStyle.Bold, ColAmber, TextAnchor.MiddleLeft);
                SetBox(tag.rectTransform, 12, -7, 250, 18);
                var name = MakeText("Name", brt, m.Title, 14, FontStyle.Bold, ColText, TextAnchor.MiddleLeft);
                SetBox(name.rectTransform, 12, -25, 250, 24);
                string metaStr = m.IsFreeSail ? "無時間限制 · 隨時切換海象" : $"{m.Targets.Length} 名待救 · 限時 {Mathf.RoundToInt(m.TimeLimit / 60f)} 分鐘";
                var meta = MakeText("Meta", brt, metaStr, 10, FontStyle.Normal, ColMuted, TextAnchor.MiddleLeft);
                SetBox(meta.rectTransform, 12, -50, 250, 18);
            }
            var startBtn = MakeButton("BtnStart", sprt, "出航執行任務", 18, new Color(0.90f, 0.31f, 0.09f, 1f), () => OnStartMission?.Invoke(_selectedMissionIdx));
            SetBox(startBtn.GetComponent<RectTransform>(), 26, -348, 250, 44);
            _smallPanel.SetActive(false);

            // Weather Preview chips
            var wl = MakeText("WeatherLbl", crt, "海象預覽：", 12, FontStyle.Normal, ColMuted, TextAnchor.MiddleRight);
            SetBox(wl.rectTransform, 250, -404, 86, 26);
            string[] wLabels = { "破曉", "濃霧", "暴雨夜" };
            for (int w = 0; w < 3; w++)
            {
                WeatherId wid = (WeatherId)w;
                var wb = MakeButton("PrevW_" + w, crt, wLabels[w], 12, w == 0 ? new Color(0.96f, 0.42f, 0.16f, 0.5f) : ColGlass, () =>
                {
                    UpdateWeatherChips(_previewWeatherBgs, (int)wid);
                    OnSelectWeather?.Invoke(wid);
                });
                SetBox(wb.GetComponent<RectTransform>(), 342 + w * 74, -402, 68, 30);
                _previewWeatherBgs.Add(wb.GetComponent<Image>());
            }

            var hint = MakeText("Hint", crt, "操作：W/S 油門 · A/D 左右舵 · Shift 緊急全速 · Q/E 探照燈 · F 開關燈\n　　　H 霧笛 · C 視角 (追尾/艦橋/電影/俯視) · 1/2/3 海象 · 滑鼠拖曳環視 · Esc 返回", 11, FontStyle.Normal, ColMuted, TextAnchor.UpperLeft);
            SetBox(hint.rectTransform, 26, -438, 572, 46);
            UpdateModeUI();
        }

        private void SetMapModeTab(bool large)
        {
            if (_largeMapMode == large) return;
            _largeMapMode = large;
            UpdateModeUI();
            OnMapModeChanged?.Invoke(large);
        }

        private void UpdateModeUI()
        {
            if (_smallPanel != null) _smallPanel.SetActive(!_largeMapMode);
            if (_bigPanel != null) _bigPanel.SetActive(_largeMapMode);
            if (_tabBigImg != null) _tabBigImg.color = _largeMapMode ? new Color(0.96f, 0.42f, 0.16f, 0.58f) : ColGlass;
            if (_tabSmallImg != null) _tabSmallImg.color = !_largeMapMode ? new Color(0.96f, 0.42f, 0.16f, 0.58f) : ColGlass;
            if (_tabIcon != null) _tabIcon.sprite = _largeMapMode ? IcMap : IcMission;
            if (_subText != null)
                _subText.text = _largeMapMode
                    ? "大航海圖：駕駛搜救艇 104 自由探索 7.2 公里群島，發現沉船、平台、古蹟與科研設施。"
                    : "小地圖任務：經典搜救關卡，於指定時間內尋回遇難者並返港（僅在選擇小地圖時載入）。";
        }

        private void SelectMission(int idx)
        {
            _selectedMissionIdx = idx;
            for (int i = 0; i < _modeCardBgs.Count; i++)
            {
                bool active = i == idx;
                _modeCardBgs[i].color = active ? new Color(0.95f, 0.42f, 0.16f, 0.34f) : new Color(0.08f, 0.14f, 0.21f, 0.72f);
                var ol = _modeCardBgs[i].GetComponent<Outline>();
                if (ol != null) ol.effectColor = active ? ColOrange : new Color(0.75f, 0.87f, 0.95f, 0.18f);
            }
            WeatherId wid = GameConstants.Missions[idx].Weather;
            UpdateWeatherChips(_previewWeatherBgs, (int)wid);
            OnSelectWeather?.Invoke(wid);
        }

        private void BuildHud()
        {
            _hudPanel = new GameObject("HUDPanel", typeof(RectTransform));
            _hudPanel.transform.SetParent(_canvasRect, false);
            var hrt = _hudPanel.GetComponent<RectTransform>();
            StretchFull(hrt);

            // Top-Left Mission Pill
            var mPill = MakeCard("MissionPill", hrt, ColGlass, _sprRound);
            var mpt = mPill.GetComponent<RectTransform>();
            SetBox(mpt, 20, -16, 326, 66);
            AddOutline(mPill, new Color(0.75f, 0.87f, 0.95f, 0.22f));
            _missionLabelText = MakeText("MLbl", mpt, "任務 I · 晨曦海灣巡弋", 11, FontStyle.Bold, ColAmber, TextAnchor.MiddleLeft);
            SetBox(_missionLabelText.rectTransform, 14, -6, 298, 20);
            _phaseText = MakeText("MPhase", mpt, "搜救中", 13, FontStyle.Bold, ColText, TextAnchor.MiddleLeft);
            SetBox(_phaseText.rectTransform, 14, -31, 62, 24);
            _rescuedCountText = MakeText("MCount", mpt, "0 / 3", 14, FontStyle.Bold, ColGreen, TextAnchor.MiddleCenter);
            SetBox(_rescuedCountText.rectTransform, 78, -31, 132, 24);
            _timerText = MakeText("MTimer", mpt, "00:00", 14, FontStyle.Bold, ColText, TextAnchor.MiddleRight);
            SetBox(_timerText.rectTransform, 222, -31, 88, 24);

            // Top-Center Compass Heading Pill
            var comp = MakeCard("CompassPill", hrt, ColGlass, _sprPill);
            var cpRt = comp.GetComponent<RectTransform>();
            cpRt.anchorMin = new Vector2(0.5f, 1f);
            cpRt.anchorMax = new Vector2(0.5f, 1f);
            cpRt.pivot = new Vector2(0.5f, 1f);
            cpRt.anchoredPosition = new Vector2(0f, -16f);
            cpRt.sizeDelta = new Vector2(222f, 44f);
            AddOutline(comp, new Color(0.75f, 0.87f, 0.95f, 0.22f));
            AddIcon(cpRt, IcCompass, 12, -10, 24, new Color(1f, 0.74f, 0.36f, 0.95f));
            _compassHdgText = MakeText("CompassHdg", cpRt, "HDG 122°  SE", 16, FontStyle.Bold, ColAmber, TextAnchor.MiddleCenter);
            SetBox(_compassHdgText.rectTransform, 38, 0, 174, 44);

            // Top-Right Weather & Utility Buttons
            var tr = new GameObject("TopRight", typeof(RectTransform));
            tr.transform.SetParent(hrt, false);
            var trRt = tr.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(1f, 1f);
            trRt.anchorMax = new Vector2(1f, 1f);
            trRt.pivot = new Vector2(1f, 1f);
            trRt.anchoredPosition = new Vector2(-20f, -16f);
            trRt.sizeDelta = new Vector2(300f, 70f);

            var helpBtn = MakeButton("BtnHelp", trRt, "說明 ?", 12, new Color(0.10f, 0.28f, 0.40f, 0.92f), () => ShowHelp(true));
            SetBox(helpBtn.GetComponent<RectTransform>(), 0, 0, 78, 29);

            string[] wl = { "破曉", "濃霧", "夜嵐" };
            for (int w = 0; w < 3; w++)
            {
                WeatherId wid = (WeatherId)w;
                var b = MakeButton("HudW_" + w, trRt, wl[w], 12, w == 0 ? new Color(0.96f, 0.42f, 0.16f, 0.45f) : ColGlass, () => OnSelectWeather?.Invoke(wid));
                SetBox(b.GetComponent<RectTransform>(), 86 + w * 72, 0, 68, 29);
                _hudWeatherImgs.Add(b.GetComponent<Image>());
            }

            var camBtn = MakeButton("BtnCam", trRt, "追尾視角", 12, ColGlass, () => OnCycleCamera?.Invoke());
            SetBox(camBtn.GetComponent<RectTransform>(), 0, -35, 68, 29);
            _camBtnText = camBtn.GetComponentInChildren<Text>();

            var lightBtn = MakeButton("BtnLight", trRt, "探照燈", 12, new Color(0.96f, 0.42f, 0.16f, 0.45f), () => OnToggleLight?.Invoke());
            SetBox(lightBtn.GetComponent<RectTransform>(), 74, -35, 72, 29);
            _lightBtnImg = lightBtn.GetComponent<Image>();

            var audBtn = MakeButton("BtnAudio", trRt, "音效 開", 12, new Color(0.26f, 0.88f, 0.58f, 0.32f), () => OnToggleAudio?.Invoke());
            SetBox(audBtn.GetComponent<RectTransform>(), 152, -35, 68, 29);
            _audioBtnImg = audBtn.GetComponent<Image>();
            _audioBtnText = audBtn.GetComponentInChildren<Text>();

            var pauseBtn = MakeButton("BtnPause", trRt, "暫停", 12, ColGlass, () => OnTogglePause?.Invoke());
            SetBox(pauseBtn.GetComponent<RectTransform>(), 226, -35, 68, 29);

            // Winch Rescue Progress Bar
            _winchBox = MakeCard("WinchBox", hrt, ColGlassStrong, _sprRound);
            var wbrt = _winchBox.GetComponent<RectTransform>();
            wbrt.anchorMin = new Vector2(0.5f, 1f);
            wbrt.anchorMax = new Vector2(0.5f, 1f);
            wbrt.pivot = new Vector2(0.5f, 1f);
            wbrt.anchoredPosition = new Vector2(0f, -122f);
            wbrt.sizeDelta = new Vector2(460f, 70f);
            AddOutline(_winchBox, ColGreen);
            _winchTitle = MakeText("WinchTitle", wbrt, "正在救援遇難船員…", 12, FontStyle.Bold, ColGreen, TextAnchor.MiddleCenter);
            SetBox(_winchTitle.rectTransform, 12, -8, 436, 22);
            var wTrack = MakePanel("WinchTrack", wbrt, new Color(1f, 1f, 1f, 0.16f)).GetComponent<RectTransform>();
            SetBox(wTrack, 18, -40, 424, 12);
            var wFillGo = MakePanel("WinchFill", wTrack, ColGreen);
            _winchFill = wFillGo.GetComponent<RectTransform>();
            _winchFill.anchorMin = Vector2.zero; _winchFill.anchorMax = new Vector2(0f, 1f); _winchFill.offsetMin = Vector2.zero; _winchFill.offsetMax = Vector2.zero;
            AddPanelPop(_winchBox, 0.22f, 0.92f, 18f);
            _winchBox.SetActive(false);

            // VHF Radio Dispatch Banner
            _radioBox = MakeCard("RadioBox", hrt, ColGlassStrong, _sprRound);
            var rbrt = _radioBox.GetComponent<RectTransform>();
            rbrt.anchorMin = new Vector2(0.5f, 0f);
            rbrt.anchorMax = new Vector2(0.5f, 0f);
            rbrt.pivot = new Vector2(0.5f, 0f);
            rbrt.anchoredPosition = new Vector2(-92f, 22f);
            rbrt.sizeDelta = new Vector2(656f, 88f);
            AddOutline(_radioBox, new Color(1f, 0.71f, 0.27f, 0.55f));
            var rTag = MakeText("RadioTag", rbrt, "VHF CH-16 搜救無線電", 10, FontStyle.Bold, ColAmber, TextAnchor.MiddleCenter);
            SetBox(rTag.rectTransform, 16, -7, 624, 16);
            _radioText = MakeText("RadioTxt", rbrt, "", 12, FontStyle.Normal, ColText, TextAnchor.MiddleCenter);
            SetBox(_radioText.rectTransform, 18, -25, 620, 56);
            AddPanelPop(_radioBox, 0.25f, 0.93f, -20f);
            _radioBox.SetActive(false);

            // Bottom-Right Helm Cluster
            var helm = MakeCard("HelmCard", hrt, ColGlass, _sprRound);
            var helmRt = helm.GetComponent<RectTransform>();
            helmRt.anchorMin = new Vector2(1f, 0f);
            helmRt.anchorMax = new Vector2(1f, 0f);
            helmRt.pivot = new Vector2(1f, 0f);
            helmRt.anchoredPosition = new Vector2(-20f, 20f);
            helmRt.sizeDelta = new Vector2(246f, 168f);
            AddOutline(helm, new Color(0.75f, 0.87f, 0.95f, 0.22f));

            _speedText = MakeText("Speed", helmRt, "0.0", 34, FontStyle.Bold, ColText, TextAnchor.MiddleLeft);
            SetBox(_speedText.rectTransform, 14, -8, 130, 44);
            var unit = MakeText("Unit", helmRt, "KTS", 12, FontStyle.Bold, ColCyan, TextAnchor.MiddleRight);
            SetBox(unit.rectTransform, 150, -10, 80, 18);
            _throttleLabelText = MakeText("TLabel", helmRt, "STOP", 11, FontStyle.Bold, ColAmber, TextAnchor.MiddleRight);
            SetBox(_throttleLabelText.rectTransform, 140, -29, 90, 18);

            // Throttle bar
            MakeText("ThrLbl", helmRt, "油門", 11, FontStyle.Normal, ColMuted, TextAnchor.MiddleLeft).rectTransform.anchoredPosition = new Vector2(14, -60);
            SetBox(helmRt.Find("ThrLbl").GetComponent<RectTransform>(), 14, -56, 36, 18);
            var tTrack = MakePanel("ThrTrack", helmRt, new Color(1f, 1f, 1f, 0.14f)).GetComponent<RectTransform>();
            SetBox(tTrack, 54, -61, 176, 8);
            var tCenter = MakePanel("TC", tTrack, new Color(1f, 1f, 1f, 0.45f)).GetComponent<RectTransform>();
            tCenter.anchorMin = new Vector2(0.33f, 0f); tCenter.anchorMax = new Vector2(0.33f, 1f); tCenter.sizeDelta = new Vector2(2f, 0f);
            _throttleFill = MakePanel("TFill", tTrack, ColAmber).GetComponent<RectTransform>();

            // Rudder bar
            var rl = MakeText("RudLbl", helmRt, "舵角", 11, FontStyle.Normal, ColMuted, TextAnchor.MiddleLeft);
            SetBox(rl.rectTransform, 14, -82, 36, 18);
            var rTrack = MakePanel("RudTrack", helmRt, new Color(1f, 1f, 1f, 0.14f)).GetComponent<RectTransform>();
            SetBox(rTrack, 54, -87, 176, 8);
            _rudderNeedle = MakePanel("RNeedle", rTrack, ColCyan).GetComponent<RectTransform>();
            _rudderNeedle.sizeDelta = new Vector2(8f, 12f);

            // Hull integrity bar
            var hl = MakeText("HullLbl", helmRt, "船體", 11, FontStyle.Normal, ColMuted, TextAnchor.MiddleLeft);
            SetBox(hl.rectTransform, 14, -108, 36, 18);
            var hTrack = MakePanel("HullTrack", helmRt, new Color(1f, 1f, 1f, 0.14f)).GetComponent<RectTransform>();
            SetBox(hTrack, 54, -113, 134, 8);
            var hFillGo = MakePanel("HullFill", hTrack, ColGreen);
            _hullFill = hFillGo.GetComponent<RectTransform>();
            _hullFillImg = hFillGo.GetComponent<Image>();
            _hullFill.anchorMin = Vector2.zero; _hullFill.anchorMax = new Vector2(1f, 1f); _hullFill.offsetMin = Vector2.zero; _hullFill.offsetMax = Vector2.zero;
            _hullPctText = MakeText("HullPct", helmRt, "100%", 11, FontStyle.Bold, ColText, TextAnchor.MiddleRight);
            SetBox(_hullPctText.rectTransform, 190, -108, 42, 18);

            // Depth / Wave / Onboard pills
            _depthText = MakeText("DepthTxt", helmRt, "水深 18m", 11, FontStyle.Normal, ColText, TextAnchor.MiddleCenter);
            SetBox(_depthText.rectTransform, 10, -134, 72, 24);
            _waveText = MakeText("WaveTxt", helmRt, "浪高 1.6m", 11, FontStyle.Normal, ColText, TextAnchor.MiddleCenter);
            SetBox(_waveText.rectTransform, 86, -134, 74, 24);
            _onboardText = MakeText("OnboardTxt", helmRt, "在船 0", 11, FontStyle.Normal, ColGreen, TextAnchor.MiddleCenter);
            SetBox(_onboardText.rectTransform, 164, -134, 72, 24);
        }

        private void InitRadarAndInclinometer()
        {
            var hrt = _hudPanel.GetComponent<RectTransform>();

            // Marine Radar Card (Bottom-Left)
            var rPanel = MakeCard("RadarPanel", hrt, ColGlass, _sprRound);
            var rRt = rPanel.GetComponent<RectTransform>();
            rRt.anchorMin = new Vector2(0f, 0f);
            rRt.anchorMax = new Vector2(0f, 0f);
            rRt.pivot = new Vector2(0f, 0f);
            rRt.anchoredPosition = new Vector2(20f, 20f);
            rRt.sizeDelta = new Vector2(188f, 210f);
            AddOutline(rPanel, new Color(0.26f, 0.88f, 0.58f, 0.35f));

            _radarTex = new Texture2D(RADAR_RES, RADAR_RES, TextureFormat.RGBA32, false);
            _radarTex.filterMode = FilterMode.Bilinear;
            _radarBase = new Color32[RADAR_RES * RADAR_RES];
            _radarPixels = new Color32[RADAR_RES * RADAR_RES];
            BakeRadarStaticMask();

            var rMask = MakePanel("RadarMask", rRt, Color.white).GetComponent<Image>();
            rMask.sprite = _sprCircle;
            rMask.type = Image.Type.Simple;
            rMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            SetBox(rMask.rectTransform, 14, -12, 160, 160);
            var rBg = MakePanel("RadarBg", rMask.rectTransform, new Color(0.02f, 0.09f, 0.075f, 0.95f)).GetComponent<Image>();
            StretchFull(rBg.rectTransform);
            var rImgGo = new GameObject("RadarImg", typeof(RectTransform), typeof(RawImage));
            rImgGo.transform.SetParent(rMask.rectTransform, false);
            var ri = rImgGo.GetComponent<RawImage>();
            ri.texture = _radarTex;
            StretchFull(rImgGo.GetComponent<RectTransform>());
            var rRing = MakePanel("RadarRing", rRt, new Color(0.30f, 0.88f, 0.62f, 0.85f)).GetComponent<Image>();
            rRing.sprite = _sprRing;
            rRing.type = Image.Type.Simple;
            rRing.raycastTarget = false;
            SetBox(rRing.rectTransform, 10, -8, 168, 168);

            var rngLbl = MakeText("RngLbl", rRt, "RNG 360m", 10, FontStyle.Bold, ColGreen, TextAnchor.MiddleLeft);
            SetBox(rngLbl.rectTransform, 14, -180, 80, 20);
            _radarDistText = MakeText("DistLbl", rRt, "---", 10, FontStyle.Bold, ColAmber, TextAnchor.MiddleRight);
            SetBox(_radarDistText.rectTransform, 94, -180, 80, 20);

            // Inclinometer Card (next to Helm)
            var iPanel = MakeCard("InclCard", hrt, ColGlass, _sprRound);
            var iRt = iPanel.GetComponent<RectTransform>();
            iRt.anchorMin = new Vector2(1f, 0f);
            iRt.anchorMax = new Vector2(1f, 0f);
            iRt.pivot = new Vector2(1f, 0f);
            iRt.anchoredPosition = new Vector2(-278f, 20f);
            iRt.sizeDelta = new Vector2(114f, 134f);
            AddOutline(iPanel, new Color(0.75f, 0.87f, 0.95f, 0.22f));

            _inclTex = new Texture2D(INCL_RES, INCL_RES, TextureFormat.RGBA32, false);
            _inclPixels = new Color32[INCL_RES * INCL_RES];
            var iMask = MakePanel("InclMask", iRt, Color.white).GetComponent<Image>();
            iMask.sprite = _sprCircle;
            iMask.type = Image.Type.Simple;
            iMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            SetBox(iMask.rectTransform, 9, -10, 96, 96);
            var iBg = MakePanel("InclBg", iMask.rectTransform, new Color(0.06f, 0.12f, 0.17f, 0.95f)).GetComponent<Image>();
            StretchFull(iBg.rectTransform);
            var iImgGo = new GameObject("InclImg", typeof(RectTransform), typeof(RawImage));
            iImgGo.transform.SetParent(iMask.rectTransform, false);
            iImgGo.GetComponent<RawImage>().texture = _inclTex;
            StretchFull(iImgGo.GetComponent<RectTransform>());
            var iRing = MakePanel("InclRing", iRt, new Color(0.78f, 0.88f, 0.96f, 0.75f)).GetComponent<Image>();
            iRing.sprite = _sprRing;
            iRing.type = Image.Type.Simple;
            iRing.raycastTarget = false;
            SetBox(iRing.rectTransform, 4, -5, 106, 106);

            _inclRollText = MakeText("InclR", iRt, "R 0°", 10, FontStyle.Bold, ColMuted, TextAnchor.MiddleLeft);
            SetBox(_inclRollText.rectTransform, 10, -108, 46, 20);
            _inclPitchText = MakeText("InclP", iRt, "P 0°", 10, FontStyle.Bold, ColMuted, TextAnchor.MiddleRight);
            SetBox(_inclPitchText.rectTransform, 56, -108, 48, 20);
        }

        private void BakeRadarStaticMask()
        {
            // Terrain contour pixels precomputed once!
            float half = RADAR_RES * 0.5f;
            for (int y = 0; y < RADAR_RES; y++)
            {
                for (int x = 0; x < RADAR_RES; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 0.99f)
                    {
                        _radarBase[y * RADAR_RES + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    bool ring = Mathf.Abs(r - 0.33f) < 0.015f || Mathf.Abs(r - 0.66f) < 0.015f || r > 0.96f;
                    bool cross = Mathf.Abs(dx) < 0.01f || Mathf.Abs(dy) < 0.01f;
                    _radarBase[y * RADAR_RES + x] = (ring || cross)
                        ? new Color32(36, 130, 88, 220)
                        : new Color32(6, 22, 19, 230);
                }
            }
        }

        private void BuildPauseModal()
        {
            _pausePanel = MakePanel("PauseOverlay", _canvasRect, new Color(0.02f, 0.04f, 0.07f, 0.65f));
            StretchFull(_pausePanel.GetComponent<RectTransform>());
            AddPanelPop(_pausePanel, 0.20f, 1f, 0f);
            var card = MakeCard("PauseCard", _pausePanel.GetComponent<RectTransform>(), ColGlassStrong, _sprRound, new Color(0.75f, 0.87f, 0.95f, 0.4f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(400f, 340f);
            AddPanelPop(card, 0.24f, 0.90f, -10f);

            var h = MakeText("PTitle", crt, "航行暫停", 26, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
            SetBox(h.rectTransform, 20, -24, 360, 38);

            var ql = MakeText("QLbl", crt, "畫面品質", 14, FontStyle.Normal, ColMuted, TextAnchor.MiddleLeft);
            SetBox(ql.rectTransform, 36, -86, 120, 30);
            var qh = MakeButton("QualHigh", crt, "高畫質", 13, new Color(0.96f, 0.42f, 0.16f, 0.5f), () => { _qualHighImg.color = new Color(0.96f, 0.42f, 0.16f, 0.5f); _qualBalImg.color = ColGlass; OnSetHighQuality?.Invoke(true); });
            SetBox(qh.GetComponent<RectTransform>(), 190, -86, 84, 32); _qualHighImg = qh.GetComponent<Image>();
            var qb = MakeButton("QualBal", crt, "平衡效能", 13, ColGlass, () => { _qualBalImg.color = new Color(0.96f, 0.42f, 0.16f, 0.5f); _qualHighImg.color = ColGlass; OnSetHighQuality?.Invoke(false); });
            SetBox(qb.GetComponent<RectTransform>(), 280, -86, 84, 32); _qualBalImg = qb.GetComponent<Image>();

            var resume = MakeButton("BtnResume", crt, "繼續航行", 16, new Color(0.90f, 0.31f, 0.09f, 1f), () => OnTogglePause?.Invoke());
            SetBox(resume.GetComponent<RectTransform>(), 40, -156, 320, 44);
            var restart = MakeButton("BtnRestart", crt, "重新開始任務", 15, new Color(1f, 1f, 1f, 0.14f), () => OnRestartMission?.Invoke());
            SetBox(restart.GetComponent<RectTransform>(), 40, -212, 320, 42);
            var home = MakeButton("BtnHome", crt, "返回主選單", 13, new Color(1f, 1f, 1f, 0.04f), () => OnReturnTitle?.Invoke());
            SetBox(home.GetComponent<RectTransform>(), 40, -266, 98, 40);
            var setBtn = MakeButton("BtnPauseSettings", crt, "畫質設定", 13, new Color(1f, 1f, 1f, 0.10f), () => ShowSettings(true));
            SetBox(setBtn.GetComponent<RectTransform>(), 144, -266, 102, 40);
            var helpBtn = MakeButton("BtnPauseHelp", crt, "操作說明", 13, new Color(0.10f, 0.28f, 0.40f, 0.92f), () => ShowHelp(true));
            SetBox(helpBtn.GetComponent<RectTransform>(), 252, -266, 108, 40);
            _pausePanel.SetActive(false);
        }

        private void BuildEndModal()
        {
            _endPanel = MakePanel("EndOverlay", _canvasRect, new Color(0.02f, 0.04f, 0.07f, 0.68f));
            StretchFull(_endPanel.GetComponent<RectTransform>());
            AddPanelPop(_endPanel, 0.24f, 1f, 0f);
            var card = MakeCard("EndCard", _endPanel.GetComponent<RectTransform>(), ColGlassStrong, _sprRound, new Color(0.75f, 0.87f, 0.95f, 0.4f));
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(420f, 388f);
            AddPanelPop(card, 0.30f, 0.88f, -16f);

            _endBadge = MakeText("EndBadge", crt, "搜救完成", 13, FontStyle.Bold, ColGreen, TextAnchor.MiddleCenter);
            SetBox(_endBadge.rectTransform, 40, -20, 340, 24);
            _endTitle = MakeText("EndTitle", crt, "全體船員安全返港", 24, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
            SetBox(_endTitle.rectTransform, 16, -48, 388, 38);
            _endSub = MakeText("EndSub", crt, "搜救母港已記錄本次航次。", 12, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetBox(_endSub.rectTransform, 20, -90, 380, 42);

            // 2x2 Stats
            _endTime = MakeStatBox(crt, 32, -138, "耗時");
            _endHull = MakeStatBox(crt, 218, -138, "船體完整度");
            _endRescued = MakeStatBox(crt, 32, -198, "獲救人數");
            _endBest = MakeStatBox(crt, 218, -198, "最佳紀錄");

            _btnNextMission = MakeButton("BtnNext", crt, "下一任務", 16, new Color(0.90f, 0.31f, 0.09f, 1f), () =>
            {
                OnStartMission?.Invoke(Mathf.Min(3, _selectedMissionIdx + 1));
            });
            SetBox(_btnNextMission.GetComponent<RectTransform>(), 40, -264, 340, 42);
            var retry = MakeButton("BtnRetry", crt, "再次挑戰", 14, new Color(1f, 1f, 1f, 0.14f), () => OnRestartMission?.Invoke());
            SetBox(retry.GetComponent<RectTransform>(), 40, -314, 165, 40);
            var home = MakeButton("BtnEndHome", crt, "返回主選單", 14, new Color(1f, 1f, 1f, 0.08f), () => OnReturnTitle?.Invoke());
            SetBox(home.GetComponent<RectTransform>(), 215, -314, 165, 40);
            _endPanel.SetActive(false);
        }

        private Text MakeStatBox(RectTransform parent, float x, float y, string label)
        {
            var box = MakePanel("Stat_" + label, parent, new Color(1f, 1f, 1f, 0.07f)).GetComponent<RectTransform>();
            SetBox(box, x, y, 170, 50);
            var l = MakeText("L", box, label, 11, FontStyle.Normal, ColMuted, TextAnchor.MiddleCenter);
            SetBox(l.rectTransform, 4, -4, 162, 18);
            var v = MakeText("V", box, "--", 18, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
            SetBox(v.rectTransform, 4, -22, 162, 24);
            return v;
        }

        public void SetActivePhase(GamePhase phase, WeatherId weatherId)
        {
            _currentPhase = phase;
            _pauseHiddenByModal = false;
            if (_homePanel != null) _homePanel.SetActive(phase == GamePhase.Home);
            _titlePanel.SetActive(phase == GamePhase.Title);
            _hudPanel.SetActive(phase == GamePhase.Playing);
            _pausePanel.SetActive(phase == GamePhase.Paused);
            _endPanel.SetActive(phase == GamePhase.Victory || phase == GamePhase.Failed);
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            if (_helpPanel != null) _helpPanel.SetActive(false);
            UpdateWeatherChips(_hudWeatherImgs, (int)weatherId);
            UpdateWeatherChips(_previewWeatherBgs, (int)weatherId);
        }

        /// <summary>Shows only the lightweight home landing page before the 3D world is built.</summary>
        public void ShowHomeOnly()
        {
            _currentPhase = GamePhase.Home;
            _pauseHiddenByModal = false;
            if (_homePanel != null) _homePanel.SetActive(true);
            _titlePanel.SetActive(false);
            _hudPanel.SetActive(false);
            _pausePanel.SetActive(false);
            _endPanel.SetActive(false);
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            if (_helpPanel != null) _helpPanel.SetActive(false);
        }

        public void RefreshStatusToggles(WeatherId wid, CamMode camMode, bool lightOn, bool audioOn)
        {
            UpdateWeatherChips(_hudWeatherImgs, (int)wid);
            UpdateWeatherChips(_previewWeatherBgs, (int)wid);
            if (_camBtnText != null) _camBtnText.text = CameraRig.ModeButtonLabels[(int)camMode];
            if (_lightBtnImg != null) _lightBtnImg.color = lightOn ? new Color(0.96f, 0.42f, 0.16f, 0.45f) : ColGlass;
            if (_audioBtnImg != null) _audioBtnImg.color = audioOn ? new Color(0.26f, 0.88f, 0.58f, 0.34f) : ColGlass;
            if (_audioBtnText != null) _audioBtnText.text = audioOn ? "音效 開" : "音效 關";
        }

        public void ShowEndScreen(MissionManager mm, VesselPhysics phys)
        {
            bool win = mm.Phase == GamePhase.Victory;
            bool explore = mm.CurrentMission.Id == "exploration";
            _selectedMissionIdx = mm.CurrentMissionIndex;
            _endBadge.text = win ? (explore ? "探索完成" : "搜救完成") : "任務中止";
            _endBadge.color = win ? ColGreen : ColRed;
            _endTitle.text = win ? (explore ? "大航海圖全數探索完畢" : "全體船員安全返港") : "搜救任務失敗";
            _endSub.text = win ? (explore ? "所有探索點均已記錄於航海日誌，海巡隊感謝你的探索！" : $"任務「{mm.CurrentMission.Title}」圓滿達成，搜救母港已記錄航次。") : mm.FailReason;
            _endTime.text = FormatTime(mm.ElapsedTime);
            _endHull.text = $"{Mathf.RoundToInt(phys.HullIntegrity)}%";
            _endRescued.text = explore ? $"{mm.RescuedCount}" : $"{mm.RescuedCount} / {mm.TotalTargets}";
            _endBest.text = mm.BestTimeSeconds > 0f ? FormatTime(mm.BestTimeSeconds) : "--:--";
            _btnNextMission.SetActive(win && !explore && mm.CurrentMissionIndex < 2);
        }

        public void UpdateHUD(float dt, VesselPhysics phys, MissionManager mm, RescueTargets targets, WeatherController weather, Camera mainCam, ExplorationSystem explore = null)
        {
            // Screen flashes
            _lightningFlash.color = new Color(0.84f, 0.90f, 1f, Mathf.Clamp01(weather.LightningLevel * 0.24f));
            _damageFlash.color = new Color(1f, 0.18f, 0.12f, Mathf.Clamp01(phys.LastImpactStrength * 0.55f));

            if (mm.Phase != GamePhase.Playing)
            {
                HideAllMarkers();
                if (_guideCard != null) _guideCard.SetActive(false);
                if (_tutorialCard != null && mm.Phase != GamePhase.Paused) _tutorialCard.SetActive(false);
                return;
            }
            if (_guideCard != null && !_guideCard.activeSelf) _guideCard.SetActive(true);
            if (Mathf.Abs(phys.HullIntegrity - _lastHullShown) > 25f) _lastHullShown = phys.HullIntegrity;

            bool isExplore = mm.CurrentMission.Id == "exploration";
            _missionLabelText.text = mm.CurrentMission.Code;
            _phaseText.text = isExplore ? "探索中" : (mm.ReturningToHarbor ? "返港中" : "搜救中");
            _phaseText.color = mm.ReturningToHarbor ? ColGreen : ColText;
            if (isExplore && explore != null)
            {
                _rescuedCountText.text = $"◆ {explore.DiscoveredCount} / {explore.Total}";
                _endRescued.text = $"{explore.DiscoveredCount} / {explore.Total}";
            }
            else
            {
                _rescuedCountText.text = $"{mm.RescuedCount} / {mm.TotalTargets}";
            }
            float displaySec = (!mm.CurrentMission.IsFreeSail && mm.CurrentMission.TimeLimit > 0f)
                ? Mathf.Max(0f, mm.CurrentMission.TimeLimit - mm.ElapsedTime)
                : mm.ElapsedTime;
            _timerText.text = FormatTime(displaySec);

            float hdg = phys.HeadingDeg;
            _compassHdgText.text = $"HDG {Mathf.RoundToInt(hdg):000}°  {Cardinal(hdg)}";

            _speedText.text = Mathf.Abs(phys.SpeedKnots).ToString("0.0");
            _throttleLabelText.text = phys.Throttle > 1.05f ? "FLANK" : phys.Throttle > 0.12f ? "AHEAD" : phys.Throttle < -0.1f ? "ASTERN" : "STOP";

            // Telegraph bar (zero at 0.333)
            float tNorm = Mathf.Clamp((phys.Throttle + 0.5f) / 1.82f, 0f, 1f);
            float tZero = 0.275f;
            float tMin = Mathf.Min(tZero, tNorm);
            float tMax = Mathf.Max(tZero, tNorm);
            _throttleFill.anchorMin = new Vector2(tMin, 0f);
            _throttleFill.anchorMax = new Vector2(tMax, 1f);
            _throttleFill.offsetMin = Vector2.zero; _throttleFill.offsetMax = Vector2.zero;

            // Rudder needle
            float rNorm = Mathf.Clamp01(phys.Rudder * 0.48f + 0.5f);
            _rudderNeedle.anchorMin = new Vector2(rNorm, 0.5f);
            _rudderNeedle.anchorMax = new Vector2(rNorm, 0.5f);
            _rudderNeedle.anchoredPosition = Vector2.zero;

            // Hull bar
            float hp = Mathf.Clamp01(phys.HullIntegrity / 100f);
            _hullFill.anchorMax = new Vector2(hp, 1f);
            _hullFillImg.color = hp > 0.55f ? ColGreen : hp > 0.28f ? ColAmber : ColRed;
            _hullPctText.text = $"{Mathf.RoundToInt(phys.HullIntegrity)}%";

            _depthText.text = $"水深 {Mathf.RoundToInt(phys.CurrentDepth)}m";
            _waveText.text = $"浪高 {weather.CurrentPreset.WaveHeightLabel}";
            _onboardText.text = isExplore ? $"探索 {explore?.DiscoveredCount ?? 0}" : $"在船 {mm.RescuedCount}";

            // Winch progress (with pulsing scale animation)
            _winchBox.SetActive(mm.WinchActive);
            if (mm.WinchActive)
            {
                _winchTitle.text = mm.WinchLabel;
                _winchFill.anchorMax = new Vector2(Mathf.Clamp01(mm.WinchProgress), 1f);
                float pulse = 1f + 0.018f * Mathf.Sin(Time.unscaledTime * 5.5f);
                _winchBox.transform.localScale = new Vector3(pulse, pulse, 1f);
            }

            // Radio dispatch
            _radioBox.SetActive(mm.RadioTimer > 0f);
            if (mm.RadioTimer > 0f) _radioText.text = mm.RadioMessage;

            // Low-hull warning blink on hull bar + hull label
            if (phys.HullIntegrity < 30f)
            {
                float blink = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 9f);
                _hullPctText.color = Color.Lerp(ColRed, ColText, blink);
                _hullFillImg.color = Color.Lerp(new Color(1f, 0.12f, 0.1f, 1f), new Color(1f, 0.55f, 0.2f, 1f), blink);
            }
            else
            {
                _hullPctText.color = ColText;
            }

            UpdateRadar(dt, phys, mm, targets, explore);
            UpdateInclinometer(phys);
            UpdateWorldMarkers(mainCam, phys, mm, targets, explore);
            UpdateGuides(dt, phys, mm, targets, explore);
        }

        /// <summary>
        /// Drives the top objective guidance bar, first-time tutorial banner and damage/hull warning toast
        /// so the player always knows where to sail and why the hull is dropping.
        /// </summary>
        private void UpdateGuides(float dt, VesselPhysics phys, MissionManager mm, RescueTargets targets, ExplorationSystem explore)
        {
            Vector3 bp = phys.transform.position;

            // --- Nearest objective + relative direction ---
            string name = "", sub = "";
            float bestD = float.MaxValue;
            Vector2 bestPos = Vector2.zero;
            bool hasTarget = false;
            bool isExplore = mm.CurrentMission.Id == "exploration";

            if (isExplore && explore != null)
            {
                for (int i = 0; i < explore.Sites.Count; i++)
                {
                    var s = explore.Sites[i];
                    if (s.Discovered) continue;
                    float d = Vector2.Distance(new Vector2(bp.x, bp.z), s.Pos);
                    if (d < bestD) { bestD = d; bestPos = s.Pos; name = s.Name; hasTarget = true; }
                }
                if (!hasTarget)
                {
                    name = "所有探索點已完成！可自由巡航或按 1／2／3 切換海象";
                    sub = $"已探索 {explore.DiscoveredCount} / {explore.Total}";
                }
            }
            else if (mm.ReturningToHarbor)
            {
                bestPos = ArchipelagoWorld.ActiveDropoffPos;
                bestD = Vector2.Distance(new Vector2(bp.x, bp.z), bestPos);
                name = "返回搜救母港泊位（綠色光柱）";
                hasTarget = true;
            }
            else
            {
                for (int i = 0; i < targets.Items.Count; i++)
                {
                    var it = targets.Items[i];
                    if (it.Rescued) continue;
                    float d = Vector2.Distance(new Vector2(bp.x, bp.z), new Vector2(it.Def.X, it.Def.Z));
                    if (d < bestD) { bestD = d; bestPos = new Vector2(it.Def.X, it.Def.Z); name = it.Def.Label; hasTarget = true; }
                }
            }

            if (_guideCard != null)
            {
                if (hasTarget)
                {
                    float bearing = Mathf.Atan2(bestPos.x - bp.x, bestPos.y - bp.z) * Mathf.Rad2Deg;
                    float rel = Mathf.DeltaAngle(phys.HeadingDeg, bearing);
                    string dir = RelativeDir(rel);
                    _guideText.text = $"➤ 下一個目標：{name}  ·  {Mathf.RoundToInt(bestD)}m  ·  {dir}";
                    _guideSubText.text = mm.WinchActive
                        ? "保持靠近目標，直到進度條完成"
                        : (isExplore ? "駛入橙色光柱範圍內停留約 1 秒即可發現（Bearing 方位已顯示）" : (mm.ReturningToHarbor ? "駛入綠色光柱內靠泊交人" : "駛近救生筏並停留即可救起"));
                }
                else
                {
                    _guideText.text = $"➤ {name}";
                    _guideSubText.text = sub;
                }
                _guideCard.SetActive(phys.HullIntegrity >= 30f || mm.WinchActive);
            }

            // --- Tutorial banner timer ---
            if (_tutorialCard != null && _tutorialCard.activeSelf)
            {
                _tutorialTimer -= Time.unscaledDeltaTime;
                if (_tutorialTimer <= 0f) _tutorialCard.SetActive(false);
            }

            // --- Damage toast (hull drop detection) ---
            float drop = _lastHullShown - phys.HullIntegrity;
            if (drop > 0.8f)
            {
                ShowToast($"⚠ 撞擊！船體受損 -{Mathf.RoundToInt(drop)}%（剩餘 {Mathf.RoundToInt(phys.HullIntegrity)}%）— 小心島岸、礁石與浮標", 4.0f);
            }
            _lastHullShown = phys.HullIntegrity;

            if (_toastCard != null && _toastCard.activeSelf)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(_toastTimer * 2f);
                var cg = _toastCard.GetComponent<CanvasGroup>();
                if (cg == null) cg = _toastCard.AddComponent<CanvasGroup>();
                cg.alpha = a;
                if (_toastTimer <= 0f) _toastCard.SetActive(false);
            }
            if (phys.HullIntegrity < 30f && phys.HullIntegrity > 0f && (_tutorialCard == null || !_tutorialCard.activeSelf))
            {
                if (_guideSubText != null)
                {
                    _guideSubText.text = "⚠ 船體危急！請減速遠離礁石，按 R 可重新開始任務";
                    _guideSubText.color = new Color(1f, 0.55f, 0.45f, 0.95f);
                }
            }
            else if (_guideSubText != null)
            {
                _guideSubText.color = ColMuted;
            }
        }

        private static string RelativeDir(float deltaDeg)
        {
            float a = Mathf.Abs(deltaDeg);
            if (a < 22.5f) return "正前方 ↑";
            if (a < 67.5f) return deltaDeg > 0f ? "右前方 ↗" : "左前方 ↖";
            if (a < 112.5f) return deltaDeg > 0f ? "右方 →" : "左方 ←";
            if (a < 157.5f) return deltaDeg > 0f ? "右後方 ↘" : "左後方 ↙";
            return "後方 ↓（請掉頭）";
        }

        private void UpdateRadar(float dt, VesselPhysics phys, MissionManager mm, RescueTargets targets, ExplorationSystem explore = null)
        {
            _radarSweepAngle = Mathf.Repeat(_radarSweepAngle + dt * 2.2f, 6.2831853f);
            Array.Copy(_radarBase, _radarPixels, _radarBase.Length);

            float half = RADAR_RES * 0.5f;
            float range = 360f;
            Vector3 bp = phys.transform.position;
            float yawRad = phys.transform.eulerAngles.y * Mathf.Deg2Rad;
            float cosY = Mathf.Cos(yawRad);
            float sinY = Mathf.Sin(yawRad);

            // Sample nearby coastline contours (step 2 pixels for silky speed)
            for (int y = 0; y < RADAR_RES; y += 2)
            {
                for (int x = 0; x < RADAR_RES; x += 2)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    if (nx * nx + ny * ny > 0.94f) continue;

                    // Heading-up rotation
                    float wx = bp.x + (nx * cosY + ny * sinY) * range;
                    float wz = bp.z + (-nx * sinY + ny * cosY) * range;
                    if (ArchipelagoWorld.GetTerrainHeight(wx, wz) > -0.8f)
                    {
                        Color32 land = new Color32(42, 168, 108, 220);
                        _radarPixels[y * RADAR_RES + x] = land;
                        if (x + 1 < RADAR_RES) _radarPixels[y * RADAR_RES + x + 1] = land;
                        if (y + 1 < RADAR_RES) _radarPixels[(y + 1) * RADAR_RES + x] = land;
                    }
                }
            }

            // Rotating phosphor sweep wedge
            for (int y = 0; y < RADAR_RES; y++)
            {
                for (int x = 0; x < RADAR_RES; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    if (dx * dx + dy * dy > half * half * 0.94f) continue;
                    float a = Mathf.Repeat(Mathf.Atan2(dy, dx), 6.2831853f);
                    float diff = Mathf.Repeat(_radarSweepAngle - a, 6.2831853f);
                    if (diff < 0.65f)
                    {
                        float k = 1f - diff / 0.65f;
                        int idx = y * RADAR_RES + x;
                        Color32 c = _radarPixels[idx];
                        _radarPixels[idx] = new Color32(
                            (byte)Mathf.Min(255, c.r + 36 * k),
                            (byte)Mathf.Min(255, c.g + 150 * k),
                            (byte)Mathf.Min(255, c.b + 96 * k), 240);
                    }
                }
            }

            void DrawBlip(float wx, float wz, Color32 col, int radius)
            {
                float dx = (wx - bp.x) / range;
                float dz = (wz - bp.z) / range;
                float rx = dx * cosY - dz * sinY;
                float ry = dx * sinY + dz * cosY;
                int px = Mathf.RoundToInt(half + rx * half);
                int py = Mathf.RoundToInt(half + ry * half);
                for (int oy = -radius; oy <= radius; oy++)
                    for (int ox = -radius; ox <= radius; ox++)
                    {
                        int tx = px + ox, ty = py + oy;
                        if (tx >= 0 && tx < RADAR_RES && ty >= 0 && ty < RADAR_RES && ox * ox + oy * oy <= radius * radius)
                            _radarPixels[ty * RADAR_RES + tx] = col;
                    }
            }

            // Harbor blip
            DrawBlip(ArchipelagoWorld.ActiveDropoffPos.x, ArchipelagoWorld.ActiveDropoffPos.y, new Color32(66, 232, 152, 255), mm.ReturningToHarbor ? 4 : 2);

            float nearestDist = float.MaxValue;
            if (explore != null && explore.Sites.Count > 0)
            {
                // Exploration chart: show all sites as amber blips (green once discovered) and track nearest undiscovered
                for (int i = 0; i < explore.Sites.Count; i++)
                {
                    var s = explore.Sites[i];
                    float dxz = Vector2.Distance(new Vector2(bp.x, bp.z), s.Pos);
                    if (dxz > range * 1.05f) continue;
                    DrawBlip(s.Pos.x, s.Pos.y, s.Discovered ? new Color32(70, 232, 150, 220) : new Color32(255, 190, 70, 255), s.Discovered ? 2 : 3);
                    if (!s.Discovered && dxz < nearestDist) nearestDist = dxz;
                }
            }
            else if (mm.ReturningToHarbor)
            {
                nearestDist = Vector2.Distance(new Vector2(bp.x, bp.z), ArchipelagoWorld.ActiveDropoffPos);
            }
            else
            {
                for (int i = 0; i < targets.Items.Count; i++)
                {
                    var item = targets.Items[i];
                    if (item.Rescued) continue;
                    Color32 col = item.Def.Kind == "beacon" ? new Color32(87, 214, 230, 255) : new Color32(255, 114, 52, 255);
                    DrawBlip(item.Def.X, item.Def.Z, col, 3);
                    float d = Vector2.Distance(new Vector2(bp.x, bp.z), new Vector2(item.Def.X, item.Def.Z));
                    if (d < nearestDist) nearestDist = d;
                }
            }

            // Own ship center marker
            DrawBlip(bp.x, bp.z, new Color32(255, 255, 255, 255), 2);
            _radarTex.SetPixels32(_radarPixels);
            _radarTex.Apply(false);
            _radarDistText.text = nearestDist < 9000f ? $"{Mathf.RoundToInt(nearestDist)}m" : "---";
        }

        private void UpdateInclinometer(VesselPhysics phys)
        {
            float half = INCL_RES * 0.5f;
            float rollRad = phys.RollDeg * Mathf.Deg2Rad;
            float pitchOffset = Mathf.Clamp(phys.PitchDeg * 1.4f, -24f, 24f);
            float cosR = Mathf.Cos(rollRad);
            float sinR = Mathf.Sin(rollRad);

            for (int y = 0; y < INCL_RES; y++)
            {
                for (int x = 0; x < INCL_RES; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > half - 2f)
                    {
                        _inclPixels[y * INCL_RES + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    if (r > half - 4f)
                    {
                        _inclPixels[y * INCL_RES + x] = new Color32(180, 210, 232, 200);
                        continue;
                    }
                    float rotY = -dx * sinR + dy * cosR + pitchOffset;
                    bool isHorizon = Mathf.Abs(rotY) < 1.2f;
                    bool isCenterTick = Mathf.Abs(dx) < 8f && Mathf.Abs(dy) < 1.2f;
                    if (isCenterTick) _inclPixels[y * INCL_RES + x] = new Color32(255, 180, 68, 255);
                    else if (isHorizon) _inclPixels[y * INCL_RES + x] = new Color32(240, 250, 255, 255);
                    else if (rotY > 0f) _inclPixels[y * INCL_RES + x] = new Color32(34, 78, 118, 215);
                    else _inclPixels[y * INCL_RES + x] = new Color32(14, 34, 48, 230);
                }
            }
            _inclTex.SetPixels32(_inclPixels);
            _inclTex.Apply(false);
            _inclRollText.text = $"R {Mathf.RoundToInt(phys.RollDeg)}°";
            _inclPitchText.text = $"P {Mathf.RoundToInt(phys.PitchDeg)}°";
        }

        private void UpdateWorldMarkers(Camera cam, VesselPhysics phys, MissionManager mm, RescueTargets targets, ExplorationSystem explore = null)
        {
            HideAllMarkers();
            if (cam == null) return;
            Vector3 bp = phys.transform.position;
            int slot = 0;

            void Place(Vector3 worldPos, string label, Color bgCol)
            {
                if (slot >= _markers.Count) return;
                Vector3 sp = cam.WorldToScreenPoint(worldPos);
                if (sp.z <= 0.1f) return;
                float dist = Vector3.Distance(bp, worldPos);
                if (dist > 600f) return;

                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_markerRoot, sp, null, out local))
                {
                    float halfW = _markerRoot.rect.width * 0.5f - 114f;
                    float halfH = _markerRoot.rect.height * 0.5f - 48f;
                    local.x = Mathf.Clamp(local.x, -halfW, halfW);
                    local.y = Mathf.Clamp(local.y, -halfH, halfH);
                    var m = _markers[slot++];
                    m.Rect.anchoredPosition = local;
                    m.Bg.color = bgCol;
                    m.Label.text = $"{label} · {Mathf.RoundToInt(dist)}m";
                    m.Rect.gameObject.SetActive(true);
                }
            }

            if (explore != null && explore.Sites.Count > 0)
            {
                // Nearest undiscovered exploration site world marker (within radar range)
                if (explore.NearestSite != null && explore.NearestDist < 340f)
                    Place(explore.NearestSite.LastWorldPos + Vector3.up * 7f, $"◆ {explore.NearestSite.Name} · 探索點", new Color(0.36f, 0.22f, 0.05f, 0.86f));
            }
            else if (mm.ReturningToHarbor)
            {
                Place(new Vector3(ArchipelagoWorld.ActiveDropoffPos.x, 7f, ArchipelagoWorld.ActiveDropoffPos.y), "● 返港泊位", new Color(0.08f, 0.34f, 0.22f, 0.85f));
            }
            else
            {
                for (int i = 0; i < targets.Items.Count; i++)
                {
                    var item = targets.Items[i];
                    if (item.Rescued) continue;
                    Color bg = item.Def.Kind == "beacon" ? new Color(0.08f, 0.28f, 0.34f, 0.82f) : new Color(0.36f, 0.14f, 0.06f, 0.82f);
                    Place(item.WorldPos + Vector3.up * 6f, $"● {item.Def.Label}", bg);
                }
            }
        }

        private void HideAllMarkers()
        {
            for (int i = 0; i < _markers.Count; i++) _markers[i].Rect.gameObject.SetActive(false);
        }

        private static void UpdateWeatherChips(List<Image> list, int activeIdx)
        {
            for (int i = 0; i < list.Count; i++)
                list[i].color = i == activeIdx ? new Color(0.96f, 0.42f, 0.16f, 0.52f) : ColGlass;
        }

        private static string FormatTime(float sec)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(sec));
            return $"{s / 60:00}:{s % 60:00}";
        }

        private static string Cardinal(float deg)
        {
            string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int idx = Mathf.RoundToInt(deg / 45f) % 8;
            return dirs[idx];
        }

        // ---- UI Builders ----
        private Sprite MakeSprite(string name, Vector4 border)
        {
            var tex = Resources.Load<Texture2D>("Textures/ui/" + name);
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        private void LoadUiSprites()
        {
            _sprRound = MakeSprite("rounded", new Vector4(20, 20, 20, 20));
            _sprSmall = MakeSprite("round_small", new Vector4(12, 12, 12, 12));
            _sprPill = MakeSprite("pill", new Vector4(32, 32, 32, 32));
            _sprCircle = MakeSprite("circle", Vector4.zero);
            _sprRing = MakeSprite("ring", Vector4.zero);
            _sprGlow = MakeSprite("glow", Vector4.zero);
            _sprFade = MakeSprite("fade_down", Vector4.zero);
            IcAnchor = MakeSprite("ic_anchor", Vector4.zero);
            IcCompass = MakeSprite("ic_compass", Vector4.zero);
            IcRadar = MakeSprite("ic_radar", Vector4.zero);
            IcGear = MakeSprite("ic_settings", Vector4.zero);
            IcSun = MakeSprite("ic_sun", Vector4.zero);
            IcFog = MakeSprite("ic_fog", Vector4.zero);
            IcStorm = MakeSprite("ic_storm", Vector4.zero);
            IcMap = MakeSprite("ic_map", Vector4.zero);
            IcMission = MakeSprite("ic_mission", Vector4.zero);
        }

        private Image AddIcon(RectTransform parent, Sprite sp, float x, float y, float size, Color col)
        {
            var go = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sp;
            img.color = col;
            img.raycastTarget = false;
            img.preserveAspect = true;
            SetBox(go.GetComponent<RectTransform>(), x, y, size, size);
            return img;
        }

        private static void Round(GameObject go, Sprite sp, Sprite fallback = null)
        {
            var img = go.GetComponent<Image>();
            if (img == null) return;
            var use = sp ?? fallback;
            if (use == null) return;
            img.sprite = use;
            img.type = Image.Type.Sliced;
        }

        private GameObject MakeCard(string name, RectTransform parent, Color col, Sprite sprite = null, Color? outline = null)
        {
            var go = MakePanel(name, parent, col);
            Round(go, sprite ?? _sprRound, _sprRound);
            if (outline.HasValue) AddOutline(go, outline.Value);
            return go;
        }

        private static GameObject MakePanel(string name, RectTransform parent, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = col;
            return go;
        }

        private Text MakeText(string name, RectTransform parent, string txt, int size, FontStyle style, Color col, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.text = txt;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = col;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            return t;
        }

        private GameObject MakeButton(string name, RectTransform parent, string label, int size, Color bg, Action onClick)
        {
            var go = MakeCard(name, parent, bg, _sprSmall, new Color(0.80f, 0.90f, 0.98f, 0.22f));
            var img = go.GetComponent<Image>();
            go.AddComponent<UIBtnFx>();
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.16f, 1.16f, 1f);
            cb.pressedColor = new Color(0.80f, 0.80f, 0.80f, 1f);
            cb.selectedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.4f);
            cb.colorMultiplier = 1.25f;
            cb.fadeDuration = 0.09f;
            btn.colors = cb;
            btn.onClick.AddListener(() => { OnAnyButtonClick?.Invoke(); onClick?.Invoke(); });
            if (!string.IsNullOrEmpty(label))
            {
                var t = MakeText("Lbl", go.GetComponent<RectTransform>(), label, size, FontStyle.Bold, ColText, TextAnchor.MiddleCenter);
                StretchFull(t.rectTransform);
            }
            return go;
        }

        private static void AddPanelPop(GameObject go, float duration, float startScale, float offsetY)
        {
            var pp = go.AddComponent<PanelPop>();
            pp.duration = duration;
            pp.startScale = startScale;
            pp.startOffsetY = offsetY;
        }

        private static void AddOutline(GameObject go, Color col)
        {
            var ol = go.AddComponent<Outline>();
            ol.effectColor = col;
            ol.effectDistance = new Vector2(1f, -1f);
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        private static void SetBox(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
