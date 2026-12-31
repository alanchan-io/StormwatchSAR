using System;
using System.Collections;
using System.IO;
using Stormwatch.Core;
using Stormwatch.Graphics;
using Stormwatch.Sim;
using Stormwatch.UI;
using Stormwatch.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stormwatch
{
    /// <summary>
    /// Root runtime orchestrator for Stormwatch SAR (破浪救援).
    /// Starts on a lightweight Home landing page; the 7.2 km open exploration chart (or the small mission map)
    /// is built lazily only when the player chooses it. Settings page drives quality / reflection / view distance.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        private MaritimeAudio _audio;
        private ArchipelagoWorld _world;
        private WeatherController _weather;
        private RescueVessel _vessel;
        private VesselPhysics _physics;
        private RescueTargets _targets;
        private MissionManager _missions;
        private CameraRig _cameraRig;
        private Camera _mainCam;
        private GameHUD _hud;
        private PlanarReflection _planar;
        private ExplorationSystem _exploration;
        private bool _isLargeMap = true;
        private bool _worldReady;
        private bool _busyLoading;

        private float _simTime;
        private float _echoTimer = -1f;
        private float _lighthouseHornTimer = 14f;
        private bool _endShown;
        private bool _showcaseCam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (FindFirstObjectByType<GameBootstrap>() == null)
            {
                var go = new GameObject("StormwatchBootstrap");
                go.AddComponent<GameBootstrap>();
            }
        }

        private void Awake()
        {
            GameSettings.Load();
            // Borderless fullscreen by default (no Windows title bar / desktop visible around the game).
            // Automated gallery runs pass -screen-width/-screen-height/-screen-fullscreen 0, which are respected.
            string[] bootArgs = Environment.GetCommandLineArgs();
            bool screenArgs = false;
            for (int i = 0; i < bootArgs.Length; i++)
            {
                string a = bootArgs[i];
                if (a == "-screen-fullscreen" || a == "-screen-width" || a == "-screen-height" || a == "--windowed") screenArgs = true;
            }
            if (!screenArgs)
            {
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            }
            Application.targetFrameRate = GameSettings.TargetFps < 0 ? -1 : GameSettings.TargetFps;
            Physics.gravity = new Vector3(0f, -9.81f, 0f);

            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                Destroy(l.gameObject);

            // Audio
            var audGo = new GameObject("MaritimeAudio");
            audGo.transform.SetParent(transform, false);
            audGo.AddComponent<AudioSource>();
            _audio = audGo.AddComponent<MaritimeAudio>();

            // Rescue Vessel + Buoyancy Physics (cheap; built immediately for the home showcase / later)
            var shipGo = new GameObject("RescueVessel_104");
            shipGo.transform.position = new Vector3(GameConstants.LargeSpawnPos.x, 0.8f, GameConstants.LargeSpawnPos.y);
            shipGo.transform.rotation = Quaternion.Euler(0f, GameConstants.LargeSpawnYawDeg, 0f);
            _vessel = shipGo.AddComponent<RescueVessel>();
            _vessel.BuildVessel();
            _physics = shipGo.AddComponent<VesselPhysics>();
            _physics.SetAudio(_audio);

            // Targets & Missions
            var tgtGo = new GameObject("RescueTargets");
            tgtGo.transform.SetParent(transform, false);
            _targets = tgtGo.AddComponent<RescueTargets>();
            _targets.Initialize(_audio);

            var msGo = new GameObject("MissionManager");
            msGo.transform.SetParent(transform, false);
            _missions = msGo.AddComponent<MissionManager>();
            _missions.Initialize(_targets, _audio);

            var expGo = new GameObject("ExplorationSystem");
            expGo.transform.SetParent(transform, false);
            _exploration = expGo.AddComponent<ExplorationSystem>();

            // Camera Rig (reuse existing Main Camera or create one)
            _mainCam = Camera.main;
            if (_mainCam == null)
            {
                var cGo = new GameObject("Main Camera");
                cGo.tag = "MainCamera";
                _mainCam = cGo.AddComponent<Camera>();
            }
            _cameraRig = _mainCam.GetComponent<CameraRig>();
            if (_cameraRig == null) _cameraRig = _mainCam.gameObject.AddComponent<CameraRig>();
            _mainCam.farClipPlane = GameSettings.FarClip;

            // HUD (opens on Home landing page — world is NOT loaded yet)
            var hudGo = new GameObject("GameHUD");
            hudGo.transform.SetParent(transform, false);
            _hud = hudGo.AddComponent<GameHUD>();
            _hud.BuildUI();
            WireHudEvents();
            _hud.ShowHomeOnly();
            // Apply persisted audio volume / mute from settings & play a welcome chime
            _audio.SetMasterVolume(GameSettings.AudioVolume);
            _audio.SetEnabled(GameSettings.AudioPreset > 0);
            _audio.PlayRescueSuccess();
            GameSettings.Save();

            string[] cliArgs = Environment.GetCommandLineArgs();
            for (int i = 0; i < cliArgs.Length; i++)
            {
                if ((cliArgs[i] == "--shot-dir" || cliArgs[i] == "--gallery-dir") && i + 1 < cliArgs.Length)
                    StartCoroutine(AutoShowcaseRoutine(cliArgs[i + 1]));
            }
        }

        /// <summary>Lazily builds (or switches) the 3D world only when the player starts.</summary>
        private void EnsureWorld(bool large)
        {
            if (_world == null)
            {
                var worldGo = new GameObject("ArchipelagoWorld");
                worldGo.transform.SetParent(transform, false);
                _world = worldGo.AddComponent<ArchipelagoWorld>();
                _world.BuildWorld(large);
                _isLargeMap = large;

                var wxGo = new GameObject("WeatherController");
                wxGo.transform.SetParent(transform, false);
                _weather = wxGo.AddComponent<WeatherController>();
                _weather.Initialize(_world.OceanMat, _world.RockMat, _audio);

                var planarGo = new GameObject("PlanarReflection");
                planarGo.transform.SetParent(transform, false);
                _planar = planarGo.AddComponent<PlanarReflection>();
                _planar.Initialize(_mainCam, _world.OceanMat);

                _exploration.Build(large);
                _worldReady = true;
                ApplySettings();
                if (_hud != null) _hud.SyncMapMode(large);
                return;
            }

            if (_isLargeMap != large)
            {
                _isLargeMap = large;
                _world.SetMapMode(large);
                _weather.RebindMaterials(_world.OceanMat, _world.RockMat);
                _planar.RebindOcean(_world.OceanMat);
                _exploration.Build(large);
                ApplySettings();
                if (_hud != null) _hud.SyncMapMode(large);
            }
        }

        private void ApplySettings()
        {
            Application.targetFrameRate = GameSettings.TargetFps < 0 ? -1 : GameSettings.TargetFps;
            if (_mainCam != null) _mainCam.farClipPlane = GameSettings.FarClip;
            ArchipelagoWorld.CullScale = GameSettings.CullDistanceScale;
            if (_audio != null)
            {
                _audio.SetMasterVolume(GameSettings.AudioVolume);
                _audio.SetEnabled(GameSettings.AudioPreset > 0);
            }
            if (_weather != null)
            {
                _weather.SetHighQuality(GameSettings.HighQualityPost && GameSettings.QualityPreset >= 1);
            }
            if (_planar != null)
            {
                bool refl = GameSettings.WaterReflection && GameSettings.QualityPreset >= 1;
                _planar.SetHighQuality(refl);
                _planar.ResolutionScale = GameSettings.QualityPreset >= 3 ? 0.78f : (GameSettings.QualityPreset == 2 ? 0.65f : 0.48f);
            }
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                float[] shadows = { 110f, 160f, 210f, 280f };
                urp.shadowDistance = shadows[GameSettings.QualityPreset];
            }
        }

        private void StartExploreFromHome()
        {
            if (_busyLoading) return;
            StartCoroutine(LoadFromHomeRoutine(true));
        }

        private void StartMissionsFromHome()
        {
            if (_busyLoading) return;
            StartCoroutine(LoadFromHomeRoutine(false));
        }

        private IEnumerator LoadFromHomeRoutine(bool large)
        {
            _busyLoading = true;
            _hud.SetHomeStatus(large ? "正在載入 7.2 公里大航海圖與 100 個探索點…" : "正在載入小地圖搜救區域…");
            yield return null;
            yield return null;
            EnsureWorld(large);
            _endShown = false;
            Time.timeScale = 1f;
            if (large)
            {
                _weather.ApplyWeather(WeatherId.Dawn);
                _targets.ClearTargets();
                _missions.ReturnToTitle();
                _physics.ResetToSpawn();
                _cameraRig.SetMode(CamMode.Chase);
                _cameraRig.SnapNextFrame();
                _missions.StartMission(4);
                _hud.SetActivePhase(GamePhase.Playing, WeatherId.Dawn);
                _hud.RefreshStatusToggles(WeatherId.Dawn, CamMode.Chase, _vessel.SearchlightOn, _audio.SoundEnabled);
                _hud.ShowTutorial(10f, true);
            }
            else
            {
                var m = GameConstants.Missions[Mathf.Clamp(_hud.SelectedMissionIndex, 0, 3)];
                _weather.ApplyWeather(m.Weather);
                _missions.ReturnToTitle();
                _physics.ResetToSpawn();
                _targets.SpawnMissionTargets(m);
                _cameraRig.SetMode(CamMode.Chase);
                _cameraRig.SnapNextFrame();
                _hud.SetActivePhase(GamePhase.Title, m.Weather);
                _hud.RefreshStatusToggles(m.Weather, CamMode.Chase, _vessel.SearchlightOn, _audio.SoundEnabled);
            }
            _hud.SetHomeStatus("W/S 油門 · A/D 舵 · Shift 全速 · C 視角 · F 探照燈 · Q/E 轉燈 · 1/2/3 海象 · Esc 暫停");
            _busyLoading = false;
        }

        private void SwitchMap(bool large)
        {
            if (_world != null && _isLargeMap == large) return;
            EnsureWorld(large);
            _endShown = false;
            Time.timeScale = 1f;
            _physics.ResetToSpawn();
            _missions.ReturnToTitle();
            if (large)
            {
                _targets.ClearTargets();
                _weather.ApplyWeather(WeatherId.Dawn);
            }
            else
            {
                var m = GameConstants.Missions[Mathf.Clamp(_hud.SelectedMissionIndex, 0, 3)];
                _weather.ApplyWeather(m.Weather);
                _targets.SpawnMissionTargets(m);
            }
            _cameraRig.SetMode(CamMode.Chase);
            _cameraRig.SnapNextFrame();
            var wid = _weather.CurrentPreset.Id;
            _hud.SetActivePhase(GamePhase.Title, wid);
            _hud.RefreshStatusToggles(wid, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
        }

        private void StartExplorationInternal()
        {
            if (!_worldReady || !_isLargeMap) EnsureWorld(true);
            _endShown = false;
            Time.timeScale = 1f;
            var wid = _weather.CurrentPreset.Label != null ? _weather.CurrentPreset.Id : WeatherId.Dawn;
            _weather.ApplyWeather(wid);
            _physics.ResetToSpawn();
            _targets.ClearTargets();
            _missions.StartMission(4);
            _cameraRig.SetMode(CamMode.Chase);
            _cameraRig.SnapNextFrame();
            _hud.SetActivePhase(GamePhase.Playing, wid);
            _hud.RefreshStatusToggles(wid, CamMode.Chase, _vessel.SearchlightOn, _audio.SoundEnabled);
            _hud.ShowTutorial(10f, true);
        }

        private void StartMissionInternal(int idx)
        {
            EnsureWorld(false);
            _endShown = false;
            Time.timeScale = 1f;
            _physics.ResetToSpawn();
            if (_cameraRig != null) _cameraRig.SnapNextFrame();
            var m = GameConstants.Missions[Mathf.Clamp(idx, 0, GameConstants.Missions.Length - 1)];
            _weather.ApplyWeather(m.Weather);
            _missions.StartMission(idx);
            _hud.SetActivePhase(GamePhase.Playing, _weather.CurrentPreset.Id);
            _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            _hud.ShowTutorial(10f, true);
        }

        /// <summary>Returns to the Home landing page from Title / Pause / End screens.</summary>
        private void ReturnToHome()
        {
            _endShown = false;
            Time.timeScale = 1f;
            if (_worldReady)
            {
                _physics.ResetToSpawn();
                _missions.ReturnToHome();
                if (_isLargeMap) _targets.ClearTargets();
                else _targets.SpawnMissionTargets(GameConstants.Missions[0]);
            }
            if (_hud != null)
            {
                _hud.SetActivePhase(GamePhase.Home, _weather != null ? _weather.CurrentPreset.Id : WeatherId.Dawn);
                _hud.ShowHomeOnly();
            }
        }

        private IEnumerator Shot(string dir, string file, float settle = 0.22f)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, file));
            yield return new WaitForSecondsRealtime(settle);
        }

        private bool _selfPlayAllOk = true;

        private void SP(string name, bool pass, string detail, System.Text.StringBuilder report)
        {
            if (!pass) _selfPlayAllOk = false;
            report.AppendLine($"SELFPLAY {(pass ? "PASS" : "FAIL")} {name}: {detail}");
        }

        private IEnumerator WaitUntil(Func<bool> cond, float timeout)
        {
            float tEnd = Time.realtimeSinceStartup + timeout;
            while (Time.realtimeSinceStartup < tEnd && !cond()) yield return null;
        }

        private IEnumerator SimKey(Key key)
        {
            GameInput.ClearSimPresses();
            GameInput.SimPress(key);
            yield return null;
            yield return null;
        }

        /// <summary>
        /// Full functional self-play suite: drives the real UI buttons, hotkeys, physics, audio, weather, camera and mission flows
        /// exactly like a player would, and asserts every outcome.
        /// </summary>
        private IEnumerator SelfPlayRoutine(string dir, System.Text.StringBuilder report)
        {
            _selfPlayAllOk = true;
            GameInput.TestDrive = false;
            GameInput.ClearSimPresses();
            int origQ = GameSettings.QualityPreset, origV = GameSettings.ViewDistance, origF = GameSettings.FpsLimit,
                origA = GameSettings.AudioPreset, origFol = GameSettings.FoliagePreset;
            bool origW = GameSettings.WaterReflection, origP = GameSettings.HighQualityPost;

            // ---- 1. Home buttons & modal exclusivity (Settings + Help must never be visible together) ----
            ReturnToHome();
            yield return new WaitForSecondsRealtime(0.5f);
            int sfxBefore = _audio.PlayedOneShots;
            bool hc1 = _hud.ClickButton("HomeSettings");
            yield return new WaitForSecondsRealtime(0.35f);
            bool homeSetOk = hc1 && _hud.SettingsOpen && !_hud.HelpOpen && !_hud.PauseOpen && _hud.ActiveModalCount == 1;
            yield return Shot(dir, "50_selfplay_home_settings.png");
            SP("homeSettingsButton", homeSetOk, $"clicked={hc1} settings={_hud.SettingsOpen} modals={_hud.ActiveModalCount}", report);

            bool hc2 = _hud.ClickButton("HomeHelp");
            yield return new WaitForSecondsRealtime(0.35f);
            bool excl1 = hc2 && _hud.HelpOpen && !_hud.SettingsOpen && !_hud.PauseOpen && _hud.ActiveModalCount == 1;
            yield return Shot(dir, "51_selfplay_help_exclusive.png");
            SP("modalExclusive_homeHelp", excl1, $"clicked={hc2} help={_hud.HelpOpen} settings={_hud.SettingsOpen} modals={_hud.ActiveModalCount}", report);

            bool hc3 = _hud.ClickButton("HelpClose");
            yield return new WaitForSecondsRealtime(0.25f);
            bool exclClosed = hc3 && !_hud.HelpOpen && _hud.ActiveModalCount == 0;
            SP("helpClose", exclClosed, $"clicked={hc3} modals={_hud.ActiveModalCount}", report);

            _hud.ClickButton("HomeSettings");
            yield return new WaitForSecondsRealtime(0.25f);
            bool hc4 = _hud.ClickButton("SetClose");
            yield return new WaitForSecondsRealtime(0.25f);
            bool setClosed = hc4 && !_hud.SettingsOpen && _hud.ActiveModalCount == 0;
            bool clickSfxOk = _audio.PlayedOneShots > sfxBefore && _audio.LastPlayed == "click";
            SP("settingsCloseAndClickSfx", setClosed && clickSfxOk, $"closed={setClosed} clickSfx={clickSfxOk} oneShots +{_audio.PlayedOneShots - sfxBefore} last='{_audio.LastPlayed}'", report);

            // ---- 2. Real Home -> 大航海圖 button, HUD help + Esc ----
            bool he = _hud.ClickButton("HomeExplore");
            yield return WaitUntil(() => _missions.Phase == GamePhase.Playing, 15f);
            yield return new WaitForSecondsRealtime(1.2f);
            bool exploreStartOk = he && _missions.Phase == GamePhase.Playing && _isLargeMap && _physics.HullIntegrity > 95f && _hud.TutorialVisible;
            yield return new WaitForSecondsRealtime(0.25f);
            float idleOceanVol = _audio.OceanVolume, idleEngineVol = _audio.EngineVolume;
            bool oceanProminent = idleOceanVol >= 0.55f && idleEngineVol <= 0.25f && _audio.SoundEnabled;
            SP("oceanWavesAudibleAtIdle", oceanProminent, $"oceanVol={idleOceanVol:0.00} engineVol={idleEngineVol:0.00} | {_audio.Diagnostics}", report);
            SP("homeExploreButton", exploreStartOk, $"clicked={he} phase={_missions.Phase} large={_isLargeMap} hull={_physics.HullIntegrity:0.0} tutorial={_hud.TutorialVisible}", report);

            bool bh = _hud.ClickButton("BtnHelp");
            yield return new WaitForSecondsRealtime(0.25f);
            bool bhOpen = bh && _hud.HelpOpen && _hud.ActiveModalCount == 1;
            yield return SimKey(Key.Escape);
            yield return new WaitForSecondsRealtime(0.2f);
            bool bhEsc = !_hud.HelpOpen && _hud.ActiveModalCount == 0 && _missions.Phase == GamePhase.Playing;
            SP("hudHelpAndEsc", bhOpen && bhEsc, $"open={bhOpen} escClosed={bhEsc} modals={_hud.ActiveModalCount}", report);

            // ---- 3. Camera cycle via real button & C hotkey + Bridge (first-person) upright verification ----
            _cameraRig.SetMode(CamMode.Chase);
            _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, CamMode.Chase, _vessel.SearchlightOn, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(0.5f);
            bool bc1 = _hud.ClickButton("BtnCam");
            yield return new WaitForSecondsRealtime(1.1f);
            float upDot = Vector3.Dot(_mainCam.transform.up, Vector3.up);
            float fwdY = _mainCam.transform.forward.y;
            bool bridgeOk = bc1 && _cameraRig.Mode == CamMode.Bridge && upDot > 0.85f && Mathf.Abs(fwdY) < 0.45f && _mainCam.transform.position.y > 1.2f;
            yield return Shot(dir, "52_selfplay_bridge_upright.png");
            SP("bridgeFirstPersonUpright", bridgeOk, $"mode={_cameraRig.Mode} camUpDot={upDot:0.000} camFwdY={fwdY:0.000} camY={_mainCam.transform.position.y:0.00}", report);

            _hud.ClickButton("BtnCam"); yield return new WaitForSecondsRealtime(0.25f);
            bool mCine = _cameraRig.Mode == CamMode.Cinematic;
            _hud.ClickButton("BtnCam"); yield return new WaitForSecondsRealtime(0.25f);
            bool mTac = _cameraRig.Mode == CamMode.Tactical;
            _hud.ClickButton("BtnCam"); yield return new WaitForSecondsRealtime(0.25f);
            bool mChase = _cameraRig.Mode == CamMode.Chase;
            SP("cameraButtonsAllModes", mCine && mTac && mChase, $"cinematic={mCine} tactical={mTac} chase={mChase}", report);

            yield return SimKey(Key.C); bool k1 = _cameraRig.Mode == CamMode.Bridge;
            yield return SimKey(Key.C); bool k2 = _cameraRig.Mode == CamMode.Cinematic;
            yield return SimKey(Key.C); bool k3 = _cameraRig.Mode == CamMode.Tactical;
            yield return SimKey(Key.C); bool k4 = _cameraRig.Mode == CamMode.Chase;
            SP("cameraHotkeyC", k1 && k2 && k3 && k4, $"bridge={k1} cine={k2} tactical={k3} chase={k4}", report);

            // ---- 4. Weather buttons & hotkeys + true midnight darkness ----
            _weather.ApplyWeather(WeatherId.Dawn);
            yield return new WaitForSecondsRealtime(0.5f);
            float dawnExp = _weather.SkyExposure; float dawnSun = _weather.SunIntensity;
            bool sw2 = _hud.ClickButton("HudW_2");
            yield return new WaitForSecondsRealtime(1.3f);
            float nightAmb = RenderSettings.ambientSkyColor.maxColorComponent * RenderSettings.ambientIntensity;
            bool stormDark = sw2 && _weather.CurrentPreset.Id == WeatherId.Storm && _weather.SkyExposure < 0.12f && _weather.SunIntensity < 0.4f && nightAmb < 0.08f;
            yield return Shot(dir, "53_selfplay_storm_night.png");
            SP("stormMidnightDarkSky", stormDark, $"preset={_weather.CurrentPreset.Id} skyExposure={_weather.SkyExposure:0.000} (dawn {dawnExp:0.000}) sunIntensity={_weather.SunIntensity:0.00} (dawn {dawnSun:0.00}) ambientMax={nightAmb:0.000}", report);

            // Bridge view during storm must also stay upright
            _hud.ClickButton("BtnCam");
            yield return new WaitForSecondsRealtime(0.8f);
            float sUp = Vector3.Dot(_mainCam.transform.up, Vector3.up);
            bool bridgeStormOk = _cameraRig.Mode == CamMode.Bridge && sUp > 0.85f;
            yield return Shot(dir, "54_selfplay_bridge_storm_night.png");
            SP("bridgeUprightInStorm", bridgeStormOk, $"mode={_cameraRig.Mode} upDot={sUp:0.000}", report);
            _hud.ClickButton("BtnCam"); yield return new WaitForSecondsRealtime(0.2f);
            _hud.ClickButton("BtnCam"); yield return null;
            _hud.ClickButton("BtnCam"); yield return new WaitForSecondsRealtime(0.2f);

            yield return SimKey(Key.Digit2); yield return new WaitForSecondsRealtime(0.5f);
            bool keyFog = _weather.CurrentPreset.Id == WeatherId.Fog;
            yield return SimKey(Key.Digit1); yield return new WaitForSecondsRealtime(0.5f);
            bool keyDawn = _weather.CurrentPreset.Id == WeatherId.Dawn;
            SP("weatherHotkeys123", keyFog && keyDawn, $"digit2Fog={keyFog} digit1Dawn={keyDawn}", report);

            _hud.ClickButton("HudW_1"); yield return new WaitForSecondsRealtime(0.4f);
            bool btnFog = _weather.CurrentPreset.Id == WeatherId.Fog;
            _hud.ClickButton("HudW_0"); yield return new WaitForSecondsRealtime(0.4f);
            bool btnDawn = _weather.CurrentPreset.Id == WeatherId.Dawn;
            SP("weatherButtons", btnFog && btnDawn, $"fog={btnFog} dawn={btnDawn}", report);

            // ---- 5. Light & audio buttons / hotkeys ----
            bool l0 = _vessel.SearchlightOn;
            _hud.ClickButton("BtnLight"); yield return null; yield return null;
            bool l1 = _vessel.SearchlightOn != l0;
            yield return SimKey(Key.F);
            bool l2 = _vessel.SearchlightOn == l0;
            bool a0 = _audio.SoundEnabled;
            _hud.ClickButton("BtnAudio"); yield return null; yield return null;
            bool a1 = _audio.SoundEnabled != a0;
            _hud.ClickButton("BtnAudio"); yield return null; yield return null;
            bool a2 = _audio.SoundEnabled == a0;
            SP("lightAndAudioToggles", l1 && l2 && a1 && a2, $"lightBtn={l1} lightHotkeyF={l2} audioToggle={a1}/{a2} enabled={_audio.SoundEnabled}", report);

            // ---- 6. Driving physics + engine/ocean audio reactivity ----
            _physics.DebugTeleport(ArchipelagoWorld.ActiveSpawnPos.x, ArchipelagoWorld.ActiveSpawnPos.y, ArchipelagoWorld.ActiveSpawnYawDeg);
            yield return new WaitForSecondsRealtime(0.6f);
            Vector3 p0 = _vessel.transform.position;
            float hdg0 = _physics.HeadingDeg;
            GameInput.TestDrive = true; GameInput.TestThrottleValue = 1f; GameInput.TestRudderValue = 0f;
            yield return new WaitForSecondsRealtime(2.6f);
            float spd = _physics.ForwardSpeed;
            float moved = Vector3.Distance(p0, _vessel.transform.position);
            float engVol = _audio.EngineVolume, oceanVol = _audio.OceanVolume, wakeVol = _audio.WakeVolume;
            yield return Shot(dir, "55_selfplay_sailing_dawn.png");
            GameInput.TestRudderValue = 1f;
            yield return new WaitForSecondsRealtime(1.5f);
            float hdgDelta = Mathf.Abs(Mathf.DeltaAngle(hdg0, _physics.HeadingDeg));
            GameInput.TestDrive = false; GameInput.TestThrottleValue = 0f; GameInput.TestRudderValue = 0f;
            yield return new WaitForSecondsRealtime(0.4f);
            SP("drivePhysicsAndEngineAudio", spd > 1.2f && moved > 2f && engVol > 0.25f && oceanVol > 0.2f && hdgDelta > 3f,
                $"speed={spd:0.00}m/s moved={moved:0.0}m headingDelta={hdgDelta:0.0}deg engineVol={engVol:0.00} oceanVol={oceanVol:0.00} wakeVol={wakeVol:0.00}", report);

            // ---- 7. Exploration discovery via real proximity check ----
            _exploration.ShowcaseAll = false;
            int discBefore = _exploration.DiscoveredCount;
            ExplorationSite pick = null;
            for (int i = 0; i < _exploration.Sites.Count; i++)
            {
                var s = _exploration.Sites[i];
                if (!s.Discovered && (s.Kind == "salvage" || s.Kind == "buoy")) { pick = s; break; }
            }
            bool discOk = false, discWinchOk = false;
            int sfxDiscBefore = _audio.PlayedOneShots;
            if (pick != null)
            {
                _physics.DebugTeleport(pick.Pos.x, pick.Pos.y, 0f);
                yield return WaitUntil(() => pick.Discovered, 5f);
                yield return new WaitForSecondsRealtime(0.35f);
                discOk = pick.Discovered && _exploration.DiscoveredCount > discBefore;
                discWinchOk = _missions.RadioTimer > 0f && _audio.PlayedOneShots >= sfxDiscBefore + 2;
                yield return Shot(dir, "56_selfplay_exploration_discovered.png");
            }
            SP("explorationDiscovery", discOk && discWinchOk, $"site='{(pick != null ? pick.Name : "none")}' discovered={discOk} count={_exploration.DiscoveredCount}/{_exploration.Total} radio={_missions.RadioTimer:0.0}s sfx+{_audio.PlayedOneShots - sfxDiscBefore}", report);

            // ---- 8. Pause + Settings / Help modal exclusivity + live settings application ----
            _hud.ClickButton("BtnPause");
            yield return new WaitForSecondsRealtime(0.35f);
            bool pauseOk = _missions.Phase == GamePhase.Paused && _hud.PauseOpen && _hud.ActiveModalCount == 1;
            SP("pauseButton", pauseOk, $"phase={_missions.Phase} pauseOpen={_hud.PauseOpen} modals={_hud.ActiveModalCount}", report);

            bool bpSet = _hud.ClickButton("BtnPauseSettings");
            yield return new WaitForSecondsRealtime(0.35f);
            bool pauseSettingsOk = bpSet && _hud.SettingsOpen && !_hud.PauseOpen && !_hud.HelpOpen && _hud.ActiveModalCount == 1 && _missions.Phase == GamePhase.Paused;
            yield return Shot(dir, "57_selfplay_pause_settings_exclusive.png");
            SP("pauseSettingsExclusive", pauseSettingsOk, $"clicked={bpSet} settings={_hud.SettingsOpen} pause={_hud.PauseOpen} modals={_hud.ActiveModalCount}", report);

            // live apply checks via real setting buttons
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float sh0 = urp != null ? urp.shadowDistance : 0f; int q0 = GameSettings.QualityPreset;
            _hud.ClickButton("B_畫質預設"); yield return null; yield return null;
            float sh1 = urp != null ? urp.shadowDistance : 0f;
            bool qLive = GameSettings.QualityPreset != q0 && urp != null && Mathf.Abs(sh1 - sh0) > 0.5f;
            SP("settingQualityLive", qLive, $"preset {q0}->{GameSettings.QualityPreset} shadowDistance {sh0:0}->{sh1:0}", report);

            int v0 = GameSettings.ViewDistance; float fc0 = _mainCam.farClipPlane;
            _hud.ClickButton("B_可視距離"); yield return null; yield return null;
            bool vLive = GameSettings.ViewDistance != v0 && Mathf.Abs(_mainCam.farClipPlane - fc0) > 1f;
            SP("settingViewDistanceLive", vLive, $"view {v0}->{GameSettings.ViewDistance} farClip {fc0:0}->{_mainCam.farClipPlane:0}", report);

            int f0 = GameSettings.FpsLimit;
            _hud.ClickButton("B_畫面更新率"); yield return null; yield return null;
            bool fLive = GameSettings.FpsLimit != f0 && Application.targetFrameRate == GameSettings.TargetFps;
            SP("settingFpsLive", fLive, $"fps {f0}->{GameSettings.FpsLimit} target={Application.targetFrameRate}", report);

            int aS0 = GameSettings.AudioPreset; float mv0 = _audio.MasterVolume;
            _hud.ClickButton("B_音效音量"); yield return null; yield return null;
            bool aLive = GameSettings.AudioPreset != aS0 && Mathf.Abs(_audio.MasterVolume - mv0) > 0.01f;
            SP("settingAudioLive", aLive, $"audioPreset {aS0}->{GameSettings.AudioPreset} masterVol {mv0:0.00}->{_audio.MasterVolume:0.00}", report);

            bool sc = _hud.ClickButton("SetClose");
            yield return new WaitForSecondsRealtime(0.35f);
            bool restorePause = sc && !_hud.SettingsOpen && _hud.PauseOpen && _hud.ActiveModalCount == 1;
            SP("settingsCloseRestoresPause", restorePause, $"closed={sc} pauseRestored={_hud.PauseOpen} modals={_hud.ActiveModalCount}", report);

            bool ph = _hud.ClickButton("BtnPauseHelp");
            yield return new WaitForSecondsRealtime(0.35f);
            bool pauseHelpOk = ph && _hud.HelpOpen && !_hud.PauseOpen && !_hud.SettingsOpen && _hud.ActiveModalCount == 1;
            yield return SimKey(Key.Escape);
            yield return new WaitForSecondsRealtime(0.25f);
            bool pauseHelpClosed = !_hud.HelpOpen && _hud.PauseOpen && _hud.ActiveModalCount == 1;
            SP("pauseHelpExclusiveAndEsc", pauseHelpOk && pauseHelpClosed, $"openExclusive={pauseHelpOk} escRestoresPause={pauseHelpClosed} modals={_hud.ActiveModalCount}", report);

            bool res = _hud.ClickButton("BtnResume");
            yield return new WaitForSecondsRealtime(0.35f);
            bool resumeOk = res && _missions.Phase == GamePhase.Playing && !_hud.PauseOpen && _hud.ActiveModalCount == 0;
            SP("pauseResumeButton", resumeOk, $"clicked={res} phase={_missions.Phase} modals={_hud.ActiveModalCount}", report);

            // ---- 9. Foghorn hotkey H ----
            int h0c = _audio.PlayedOneShots;
            yield return SimKey(Key.H);
            yield return new WaitForSecondsRealtime(0.2f);
            bool hornOk = _audio.PlayedOneShots > h0c && (_audio.LastPlayed == "horn" || _audio.LastPlayed == "horn_echo");
            SP("foghornHotkeyH", hornOk, $"oneShots +{_audio.PlayedOneShots - h0c} last='{_audio.LastPlayed}'", report);

            // ---- 10. Small-map title, tabs, mission preview, full rescue playthrough, victory/next/restart/fail ----
            _hud.ClickButton("BtnPause");
            yield return new WaitForSecondsRealtime(0.3f);
            bool homeBtn = _hud.ClickButton("BtnHome");
            yield return new WaitForSecondsRealtime(0.5f);
            bool homeFromPause = homeBtn && _missions.Phase == GamePhase.Home && _hud.HomeVisible && _hud.ActiveModalCount == 0;
            SP("pauseHomeButton", homeFromPause, $"clicked={homeBtn} phase={_missions.Phase} home={_hud.HomeVisible}", report);

            bool hm = _hud.ClickButton("HomeMissions");
            yield return WaitUntil(() => _missions.Phase == GamePhase.Title, 15f);
            yield return new WaitForSecondsRealtime(1.2f);
            bool titleOk = hm && _missions.Phase == GamePhase.Title && !_isLargeMap && _hud.TitleVisible && _physics.HullIntegrity > 90f;
            SP("homeMissionsButton", titleOk, $"clicked={hm} phase={_missions.Phase} large={_isLargeMap} title={_hud.TitleVisible}", report);

            _hud.ClickButton("TabBigMap"); yield return new WaitForSecondsRealtime(1.2f);
            bool tb1 = _isLargeMap && _missions.Phase == GamePhase.Title;
            _hud.ClickButton("TabSmallMap"); yield return new WaitForSecondsRealtime(1.2f);
            bool tb2 = !_isLargeMap && _missions.Phase == GamePhase.Title;
            SP("titleTabsBothWays", tb1 && tb2, $"toBig={tb1} backSmall={tb2}", report);

            // Title weather preview chips + TitleHomeBtn + Title "開始探索航行" button
            _hud.ClickButton("PrevW_1"); yield return new WaitForSecondsRealtime(0.45f);
            bool pw1 = _weather.CurrentPreset.Id == WeatherId.Fog && _hud.SelectedMissionIndex == 0;
            _hud.ClickButton("PrevW_0"); yield return new WaitForSecondsRealtime(0.45f);
            bool pw0 = _weather.CurrentPreset.Id == WeatherId.Dawn;
            SP("titleWeatherPreviewChips", pw1 && pw0, $"fogChip={pw1} dawnChip={pw0}", report);

            bool thb = _hud.ClickButton("TitleHomeBtn");
            yield return new WaitForSecondsRealtime(0.45f);
            bool titleHomeOk = thb && _missions.Phase == GamePhase.Home && _hud.HomeVisible;
            SP("titleHomeButton", titleHomeOk, $"clicked={thb} phase={_missions.Phase}", report);

            _hud.ClickButton("HomeMissions");
            yield return WaitUntil(() => _missions.Phase == GamePhase.Title, 15f);
            yield return new WaitForSecondsRealtime(0.9f);
            _hud.ClickButton("TabBigMap");
            yield return new WaitForSecondsRealtime(1.2f);
            bool be = _hud.ClickButton("BtnExplore");
            yield return WaitUntil(() => _missions.Phase == GamePhase.Playing, 6f);
            yield return new WaitForSecondsRealtime(1.3f);
            bool titleExploreBtnOk = be && _missions.Phase == GamePhase.Playing && _isLargeMap && _physics.HullIntegrity > 90f;
            SP("titleExploreButton", titleExploreBtnOk, $"clicked={be} phase={_missions.Phase} large={_isLargeMap} hull={_physics.HullIntegrity:0.0}", report);
            _hud.ClickButton("BtnPause");
            yield return new WaitForSecondsRealtime(0.35f);
            _hud.ClickButton("BtnHome");
            yield return new WaitForSecondsRealtime(0.45f);
            _hud.ClickButton("HomeMissions");
            yield return WaitUntil(() => _missions.Phase == GamePhase.Title, 15f);
            yield return new WaitForSecondsRealtime(1.0f);

            _hud.ClickButton("MissionBtn_1"); yield return new WaitForSecondsRealtime(1.0f);
            bool prev1 = _weather.CurrentPreset.Id == WeatherId.Fog && _hud.SelectedMissionIndex == 1;
            _hud.ClickButton("MissionBtn_0"); yield return new WaitForSecondsRealtime(0.8f);
            bool prev0 = _weather.CurrentPreset.Id == WeatherId.Dawn && _hud.SelectedMissionIndex == 0;
            SP("missionCardsPreview", prev1 && prev0, $"card1Fog={prev1} card0Dawn={prev0}", report);

            bool bs = _hud.ClickButton("BtnStart");
            yield return new WaitForSecondsRealtime(0.8f);
            bool startOk = bs && _missions.Phase == GamePhase.Playing && !_isLargeMap && _missions.CurrentMissionIndex == 0 && _targets.Items.Count == 3;
            SP("startMissionButton", startOk, $"clicked={bs} phase={_missions.Phase} mission={_missions.CurrentMissionIndex} targets={_targets.Items.Count}", report);

            // Winch all 3 rescue rafts by sailing/teleporting to each
            bool sawWinch = false;
            float rescueT0 = Time.realtimeSinceStartup;
            while (!_missions.ReturningToHarbor && Time.realtimeSinceStartup - rescueT0 < 22f)
            {
                RescueTargetItem active = null;
                for (int i = 0; i < _targets.Items.Count; i++)
                {
                    if (!_targets.Items[i].Rescued) { active = _targets.Items[i]; break; }
                }
                if (active == null) break;
                if (Vector2.Distance(new Vector2(_vessel.transform.position.x, _vessel.transform.position.z), new Vector2(active.Def.X, active.Def.Z)) > 6f)
                    _physics.DebugTeleport(active.Def.X, active.Def.Z, 0f);
                float tWait = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < tWait && !active.Rescued) { sawWinch |= _missions.WinchActive; yield return null; }
            }
            yield return new WaitForSecondsRealtime(0.25f);
            bool winchOk = sawWinch && _missions.RescuedCount == 3 && _missions.ReturningToHarbor;
            SP("rescueAllTargetsWinch", winchOk, $"sawWinch={sawWinch} rescued={_missions.RescuedCount}/{_missions.TotalTargets} returning={_missions.ReturningToHarbor}", report);

            _physics.DebugTeleport(ArchipelagoWorld.ActiveDropoffPos.x, ArchipelagoWorld.ActiveDropoffPos.y, 0f);
            yield return WaitUntil(() => _missions.Phase == GamePhase.Victory, 7f);
            yield return new WaitForSecondsRealtime(0.35f);
            bool victoryOk = _missions.Phase == GamePhase.Victory && _hud.EndVisible;
            yield return Shot(dir, "58_selfplay_victory.png");
            SP("returnHarborVictory", victoryOk, $"phase={_missions.Phase} endPanel={_hud.EndVisible}", report);

            bool bnext = _hud.ClickButton("BtnNext");
            yield return new WaitForSecondsRealtime(0.7f);
            bool nextOk = bnext && _missions.Phase == GamePhase.Playing && _missions.CurrentMissionIndex == 1 && _weather.CurrentPreset.Id == WeatherId.Fog;
            SP("nextMissionButton", nextOk, $"clicked={bnext} phase={_missions.Phase} mission={_missions.CurrentMissionIndex} weather={_weather.CurrentPreset.Id}", report);

            yield return SimKey(Key.R);
            yield return new WaitForSecondsRealtime(0.6f);
            bool rOk = _missions.Phase == GamePhase.Playing && _physics.HullIntegrity >= 99.9f && _missions.RescuedCount == 0;
            SP("restartHotkeyR", rOk, $"phase={_missions.Phase} hull={_physics.HullIntegrity:0.0} rescued={_missions.RescuedCount}", report);

            _hud.ClickButton("BtnPause");
            yield return new WaitForSecondsRealtime(0.3f);
            bool br = _hud.ClickButton("BtnRestart");
            yield return new WaitForSecondsRealtime(0.6f);
            bool restartBtnOk = br && _missions.Phase == GamePhase.Playing && _physics.HullIntegrity >= 99.9f && !_hud.PauseOpen;
            SP("pauseRestartButton", restartBtnOk, $"clicked={br} phase={_missions.Phase} hull={_physics.HullIntegrity:0.0}", report);

            // Failure flow: real damage pipeline until hull collapses
            for (int d = 0; d < 5; d++) { _physics.DebugApplyDamage(24f); yield return null; }
            yield return WaitUntil(() => _missions.Phase == GamePhase.Failed, 3f);
            yield return new WaitForSecondsRealtime(0.35f);
            bool failOk = _missions.Phase == GamePhase.Failed && _hud.EndVisible && _physics.HullIntegrity <= 0.1f;
            yield return Shot(dir, "59_selfplay_failed.png");
            SP("hullZeroFailedScreen", failOk, $"phase={_missions.Phase} hull={_physics.HullIntegrity:0.0} endPanel={_hud.EndVisible}", report);

            bool bhome = _hud.ClickButton("BtnEndHome");
            yield return new WaitForSecondsRealtime(0.45f);
            bool endHomeOk = bhome && _missions.Phase == GamePhase.Home && _hud.HomeVisible && _hud.ActiveModalCount == 0;
            SP("endHomeButton", endHomeOk, $"clicked={bhome} phase={_missions.Phase} home={_hud.HomeVisible}", report);

            // ---- 11. Real collision -> hull damage + toast warning + impact SFX ----
            StartMissionsFromHome();
            yield return WaitUntil(() => _missions.Phase == GamePhase.Title, 15f);
            yield return new WaitForSecondsRealtime(0.8f);
            StartMissionInternal(0);
            yield return new WaitForSecondsRealtime(0.7f);
            float hullC0 = _physics.HullIntegrity;
            int sfxC0 = _audio.PlayedOneShots;
            _physics.DebugTeleport(-42f, -36f, 0f, 1.7f);
            _physics.DebugClearCooldowns();
            var rb = _vessel.GetComponent<Rigidbody>();
            rb.linearVelocity = new Vector3(-11f, 0f, -11f);
            rb.angularVelocity = Vector3.zero;
            bool sawToast = false;
            float tC = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < tC)
            {
                sawToast |= _hud.ToastVisible;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.15f);
            bool colOk = _physics.HullIntegrity < hullC0 && _physics.HullIntegrity > 0f && sawToast && _audio.PlayedOneShots > sfxC0;
            yield return Shot(dir, "60_selfplay_collision_toast.png");
            SP("collisionToastImpactSfx", colOk, $"hull {hullC0:0.0}->{_physics.HullIntegrity:0.0} toast={sawToast} lastToast='{_hud.LastToast}' sfx+{_audio.PlayedOneShots - sfxC0} lastSfx='{_audio.LastPlayed}'", report);

            // Restore settings that were changed during the live-apply test
            GameSettings.QualityPreset = origQ; GameSettings.ViewDistance = origV; GameSettings.FpsLimit = origF;
            GameSettings.AudioPreset = origA; GameSettings.FoliagePreset = origFol; GameSettings.WaterReflection = origW; GameSettings.HighQualityPost = origP;
            GameSettings.Save();
            ApplySettings();
            GameInput.TestDrive = false;
            GameInput.ClearSimPresses();
            report.AppendLine($"SELFPLAY SUMMARY AllOk={_selfPlayAllOk}");
            yield return new WaitForSecondsRealtime(0.3f);
        }

        private IEnumerator HoldCam(Vector3 pos, Vector3 lookAt, float fov, float seconds)
        {
            float tEnd = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < tEnd)
            {
                _mainCam.transform.position = pos;
                _mainCam.transform.LookAt(lookAt);
                _mainCam.fieldOfView = fov;
                yield return null;
            }
        }

        private ExplorationSite FirstSite(string kind)
        {
            for (int i = 0; i < _exploration.Sites.Count; i++)
                if (_exploration.Sites[i].Kind == kind) return _exploration.Sites[i];
            return null;
        }

        /// <summary>
        /// Comprehensive self-test + full scene gallery (triggered by --shot-dir &lt;folder&gt; or --gallery-dir &lt;folder&gt;).
        /// Exercises the real Home -> 大航海圖 flow, drives the boat, verifies no instant death, switches map tabs
        /// back and forth, previews each weather/mission, starts every mission/camera mode, captures every POI kind,
        /// lighthouse, vessel close-ups, forests, desert island, harbor, settings & pause UI, and runs a collision test.
        /// </summary>
        private IEnumerator AutoShowcaseRoutine(string dir)
        {
            Directory.CreateDirectory(dir);
            string logPath = Path.Combine(dir, "unity_verify.log");
            var report = new System.Text.StringBuilder();
            bool allOk = true;

            // 1. Home landing page
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot(dir, "01_home.png");

            // 2. Real Home -> 開始探索·大航海圖 flow (lazy build, spawn, physics alive check, forward drive test)
            StartExploreFromHome();
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 15f && _missions.Phase != GamePhase.Playing) yield return null;
            bool bigEntered = _missions.Phase == GamePhase.Playing;
            yield return new WaitForSecondsRealtime(2.6f);
            float hullBig = _physics.HullIntegrity;
            bool bigAlive = bigEntered && _missions.Phase == GamePhase.Playing && hullBig > 90f;
            bool tutorialShown = _hud.TutorialVisible;
            int bigSites = _exploration.Total;
            yield return Shot(dir, "02_bigmap_explore_start.png");

            GameInput.TestDrive = true; GameInput.TestThrottleValue = 1f; GameInput.TestRudderValue = 0f;
            yield return new WaitForSecondsRealtime(3.0f);
            float spd = _physics.ForwardSpeed;
            float hullAfterDrive = _physics.HullIntegrity;
            bool driveOk = spd > 1.0f && hullAfterDrive > 80f && _missions.Phase == GamePhase.Playing;
            yield return Shot(dir, "03_bigmap_sailing.png");
            GameInput.TestDrive = false; GameInput.TestThrottleValue = 0f;
            report.AppendLine($"FLOW bigExplore: entered={bigEntered} phase={_missions.Phase} hullAfter2.6s={hullBig:0.0} pos={_vessel.transform.position} driveSpeed={spd:0.00}m/s hullAfterDrive={hullAfterDrive:0.0} aliveOk={bigAlive} driveOk={driveOk} tutorialShown={tutorialShown} lastCollision='{_physics.LastCollisionName}'");
            allOk &= bigAlive && driveOk && tutorialShown;

            // 3. Big map hero scenes (lighthouse, harbor, freighter, forest & arid anchor islands, all POI kinds, aerial)
            _showcaseCam = true;
            _exploration.ShowcaseAll = true;
            _weather.ApplyWeather(WeatherId.Dawn);
            yield return new WaitForSecondsRealtime(0.4f);

            Vector2 lhpBig = ArchipelagoWorld.ActiveLighthousePos;
            float lhBigY = ArchipelagoWorld.GetTerrainHeight(lhpBig.x, lhpBig.y);
            Vector3 lhBig = new Vector3(lhpBig.x, lhBigY, lhpBig.y);
            Vector2 toHBig = (ArchipelagoWorld.ActiveDropoffPos - lhpBig).normalized;
            Vector3 dirHBig = new Vector3(toHBig.x, 0f, toHBig.y);
            Vector3 perpBig = new Vector3(-dirHBig.z, 0f, dirHBig.x);
            yield return HoldCam(lhBig + dirHBig * 78f + perpBig * 30f + Vector3.up * 36f, lhBig + Vector3.up * 18f, 40f, 0.85f);
            yield return Shot(dir, "04_lighthouse_bigmap_day.png");
            yield return HoldCam(lhBig + dirHBig * 50f + perpBig * 22f + Vector3.up * 27f, lhBig + Vector3.up * 20f, 38f, 0.75f);
            yield return Shot(dir, "05_lighthouse_bigmap_close.png");

            Vector3 dropBig = new Vector3(ArchipelagoWorld.ActiveDropoffPos.x, 0f, ArchipelagoWorld.ActiveDropoffPos.y);
            yield return HoldCam(dropBig + new Vector3(58f, 25f, 64f), dropBig + new Vector3(-55f, 5f, -40f), 50f, 0.75f);
            yield return Shot(dir, "06_harbor_bigmap.png");

            Vector2 fpBig2 = ArchipelagoWorld.ActiveFreighterPos;
            Vector3 fpBig = new Vector3(fpBig2.x, 0f, fpBig2.y);
            yield return HoldCam(fpBig + new Vector3(52f, 23f, 50f), fpBig + Vector3.up * 9f, 48f, 0.75f);
            yield return Shot(dir, "07_freighter_bigmap.png");

            Vector3 forestIsl = new Vector3(-432f, 0f, -762f);
            yield return HoldCam(forestIsl + new Vector3(155f, 38f, 140f), forestIsl + Vector3.up * 15f, 50f, 0.8f);
            yield return Shot(dir, "08_forest_island_bigmap.png");
            Vector3 desertIsl = new Vector3(-270f, 0f, -30f);
            yield return HoldCam(desertIsl + new Vector3(105f, 24f, 95f), desertIsl + Vector3.up * 8f, 50f, 0.8f);
            yield return Shot(dir, "09_desert_island_bigmap.png");

            (string kind, string file, float dist, float camH, float lookH)[] poiShots =
            {
                ("oilrig", "10_poi_oilrig.png", 72f, 26f, 13f),
                ("wreck", "11_poi_wreck.png", 32f, 11f, 3f),
                ("ruin", "12_poi_ruin.png", 36f, 12f, 4f),
                ("shack", "13_poi_shack.png", 28f, 9f, 3f),
                ("plane", "14_poi_seaplane.png", 25f, 9f, 2f),
                ("buoy", "15_poi_research_buoy.png", 21f, 7f, 4f),
                ("salvage", "16_poi_salvage.png", 19f, 6f, 1.5f),
            };
            float poiAngle = 0.65f;
            foreach (var ps in poiShots)
            {
                var site = FirstSite(ps.kind);
                if (site == null) { report.AppendLine($"POI {ps.kind}: MISSING"); allOk = false; continue; }
                Vector3 sp = site.Root != null ? site.Root.position : new Vector3(site.Pos.x, 0f, site.Pos.y);
                Vector3 off = Quaternion.Euler(0f, (poiAngle += 47f), 0f) * new Vector3(0f, 0f, -ps.dist);
                Vector3 camP = sp + off + Vector3.up * ps.camH;
                yield return HoldCam(camP, sp + Vector3.up * ps.lookH, 52f, 0.65f);
                yield return Shot(dir, ps.file);
                report.AppendLine($"POI {ps.kind}: pos=({site.Pos.x:0},{site.Pos.y:0}) '{site.Name}'");
            }

            yield return HoldCam(new Vector3(-70f, 310f, 90f), new Vector3(-520f, 0f, -420f), 58f, 0.75f);
            yield return Shot(dir, "17_bigmap_aerial.png");
            _showcaseCam = false;
            _exploration.ShowcaseAll = false;
            _weather.ApplyWeather(WeatherId.Dawn);

            // 4. Back to Home then Home -> 小地圖任務 (Title screen on small map)
            ReturnToHome();
            yield return new WaitForSecondsRealtime(0.6f);
            report.AppendLine($"FLOW returnHome: phase={_missions.Phase} hudHome={_hud.HomeVisible}");
            allOk &= _missions.Phase == GamePhase.Home;

            StartMissionsFromHome();
            float ts = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - ts < 15f && _missions.Phase != GamePhase.Title) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            bool titleSmallOk = _missions.Phase == GamePhase.Title && !_isLargeMap && ArchipelagoWorld.WorldHalf < 1000f && _physics.HullIntegrity > 90f;
            yield return Shot(dir, "18_title_smallmap_dawn.png");
            report.AppendLine($"FLOW smallTitle: phase={_missions.Phase} isLarge={_isLargeMap} worldHalf={ArchipelagoWorld.WorldHalf} hull={_physics.HullIntegrity:0.0} pos={_vessel.transform.position} ok={titleSmallOk}");
            allOk &= titleSmallOk;

            // 5. Mode tab switching both ways (大航海圖探索 <-> 小地圖任務) + title "開始探索航行" button
            _hud.DebugSelectMode(true);
            yield return new WaitForSecondsRealtime(1.2f);
            bool tabBigOk = _missions.Phase == GamePhase.Title && _isLargeMap && ArchipelagoWorld.WorldHalf > 3000f && ArchipelagoWorld.ActiveDepthRes > 900;
            yield return Shot(dir, "19_title_bigmap_tab.png");
            _hud.DebugStartExploration();
            float te = 0f;
            while (te < 4f && _missions.Phase != GamePhase.Playing) { te += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSecondsRealtime(1.5f);
            bool titleExploreOk = _missions.Phase == GamePhase.Playing && _isLargeMap && _physics.HullIntegrity > 90f;
            yield return Shot(dir, "20_title_explore_started.png");
            ReturnToHome();
            yield return new WaitForSecondsRealtime(0.6f);
            StartMissionsFromHome();
            ts = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - ts < 15f && _missions.Phase != GamePhase.Title) yield return null;
            yield return new WaitForSecondsRealtime(1.0f);
            bool smallResyncOk = _missions.Phase == GamePhase.Title && !_isLargeMap && ArchipelagoWorld.WorldHalf < 1000f;
            _hud.DebugSelectMode(true);
            yield return new WaitForSecondsRealtime(1.2f);
            bool tabBig2Ok = _missions.Phase == GamePhase.Title && _isLargeMap && ArchipelagoWorld.WorldHalf > 3000f;
            yield return Shot(dir, "20b_title_bigmap_again.png");
            _hud.DebugSelectMode(false);
            yield return new WaitForSecondsRealtime(1.2f);
            bool tabBackOk = _missions.Phase == GamePhase.Title && !_isLargeMap && ArchipelagoWorld.WorldHalf < 1000f;
            yield return Shot(dir, "21_title_smallmap_back.png");
            report.AppendLine($"MODE tabs: toBig={tabBigOk} titleExploreStart={titleExploreOk} rehomeSmall={smallResyncOk} bigAgain={tabBig2Ok} toSmallBack={tabBackOk} worldHalfNow={ArchipelagoWorld.WorldHalf}");
            allOk &= tabBigOk && titleExploreOk && smallResyncOk && tabBig2Ok && tabBackOk;

            // 6. Mission selection previews (weather/scene switches with card)
            _hud.DebugSelectMission(1);
            yield return new WaitForSecondsRealtime(1.3f);
            bool prevFog = _weather.CurrentPreset.Id == WeatherId.Fog;
            yield return Shot(dir, "22_title_preview_fog.png");
            _hud.DebugSelectMission(2);
            yield return new WaitForSecondsRealtime(1.3f);
            bool prevStorm = _weather.CurrentPreset.Id == WeatherId.Storm;
            yield return Shot(dir, "23_title_preview_storm.png");
            _hud.DebugSelectMission(0);
            yield return new WaitForSecondsRealtime(0.9f);
            report.AppendLine($"PREVIEW weather: fogOk={prevFog} stormOk={prevStorm}");
            allOk &= prevFog && prevStorm;

            // 7. Start each small-map mission and camera mode
            StartMissionInternal(0);
            yield return new WaitForSecondsRealtime(1.4f);
            yield return Shot(dir, "24_mission_dawn_chase.png");
            _cameraRig.SetMode(CamMode.Bridge);
            _hud.RefreshStatusToggles(WeatherId.Dawn, CamMode.Bridge, _vessel.SearchlightOn, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(0.9f);
            yield return Shot(dir, "25_bridge_dawn.png");
            _cameraRig.SetMode(CamMode.Cinematic);
            _hud.RefreshStatusToggles(WeatherId.Dawn, CamMode.Cinematic, _vessel.SearchlightOn, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(0.9f);
            yield return Shot(dir, "26_cinematic_dawn.png");
            _cameraRig.SetMode(CamMode.Tactical);
            _hud.RefreshStatusToggles(WeatherId.Dawn, CamMode.Tactical, _vessel.SearchlightOn, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(0.9f);
            yield return Shot(dir, "27_tactical_dawn.png");

            StartMissionInternal(1);
            _cameraRig.SetMode(CamMode.Chase);
            _vessel.SearchlightOn = true;
            _hud.RefreshStatusToggles(WeatherId.Fog, CamMode.Chase, true, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(1.3f);
            yield return Shot(dir, "28_mission_fog_chase.png");

            StartMissionInternal(2);
            _cameraRig.SetMode(CamMode.Chase);
            _vessel.SearchlightOn = true;
            _hud.RefreshStatusToggles(WeatherId.Storm, CamMode.Chase, true, _audio.SoundEnabled);
            float stormStart = Time.realtimeSinceStartup;
            int stormFrames = 0;
            while (Time.realtimeSinceStartup - stormStart < 2.4f) { stormFrames++; yield return null; }
            float avgFps = stormFrames / Mathf.Max(0.01f, Time.realtimeSinceStartup - stormStart);
            yield return Shot(dir, "29_mission_storm_chase.png");
            _cameraRig.SetMode(CamMode.Bridge);
            _hud.RefreshStatusToggles(WeatherId.Storm, CamMode.Bridge, true, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot(dir, "30_bridge_storm.png");

            StartMissionInternal(3);
            _cameraRig.SetMode(CamMode.Chase);
            _hud.RefreshStatusToggles(WeatherId.Dawn, CamMode.Chase, _vessel.SearchlightOn, _audio.SoundEnabled);
            yield return new WaitForSecondsRealtime(1.3f);
            yield return Shot(dir, "31_mission_freesail.png");

            // 8. Vessel close-ups (studio overcast light, 4 angles)
            StartMissionInternal(0);
            _weather.ApplyWeather(WeatherId.Fog);
            _showcaseCam = true;
            yield return new WaitForSecondsRealtime(0.6f);
            Vector3 vp = _vessel.transform.position;
            Quaternion vr = _vessel.transform.rotation;
            yield return HoldCam(vp + vr * new Vector3(12.0f, 4.6f, 11.6f), vp + vr * new Vector3(0f, 2.3f, 0.4f), 38f, 0.85f);
            yield return Shot(dir, "32_vessel_bow34.png");
            yield return HoldCam(vp + vr * new Vector3(-15.2f, 3.6f, 1.6f), vp + vr * new Vector3(0f, 2.2f, 0.2f), 38f, 0.85f);
            yield return Shot(dir, "33_vessel_side.png");
            yield return HoldCam(vp + vr * new Vector3(-9.0f, 4.8f, -11.6f), vp + vr * new Vector3(0f, 2.1f, -0.4f), 40f, 0.85f);
            yield return Shot(dir, "34_vessel_stern.png");
            yield return HoldCam(vp + vr * new Vector3(1.0f, 9.0f, 14.2f), vp + vr * new Vector3(0f, 2.0f, 0.4f), 40f, 0.85f);
            yield return Shot(dir, "35_vessel_front_high.png");

            // 9. Small-map lighthouse day + storm night, forest, harbor, freighter
            _weather.ApplyWeather(WeatherId.Dawn);
            Vector2 lhpS = ArchipelagoWorld.ActiveLighthousePos;
            float lhSY = ArchipelagoWorld.GetTerrainHeight(lhpS.x, lhpS.y);
            Vector3 lhS = new Vector3(lhpS.x, lhSY, lhpS.y);
            Vector2 toHS = (ArchipelagoWorld.ActiveDropoffPos - lhpS).normalized;
            Vector3 dirHS = new Vector3(toHS.x, 0f, toHS.y);
            Vector3 perpS = new Vector3(-dirHS.z, 0f, dirHS.x);
            yield return HoldCam(lhS + dirHS * 95f + perpS * 32f + Vector3.up * 6.5f, lhS + Vector3.up * 15.5f, 40f, 0.9f);
            yield return Shot(dir, "36_lighthouse_smallmap.png");
            _weather.ApplyWeather(WeatherId.Storm);
            yield return HoldCam(lhS + dirHS * 82f - perpS * 24f + Vector3.up * 4.5f, lhS + Vector3.up * 17f, 40f, 1.3f);
            yield return Shot(dir, "37_lighthouse_storm_night.png");
            _weather.ApplyWeather(WeatherId.Dawn);
            yield return HoldCam(new Vector3(-22f, 6.5f, -148f), new Vector3(-108f, 17f, -98f), 46f, 0.85f);
            yield return Shot(dir, "38_forest_closeup.png");
            Vector3 pierS = new Vector3(ArchipelagoWorld.ActivePierOrigin.x, 0f, ArchipelagoWorld.ActivePierOrigin.y);
            yield return HoldCam(pierS + new Vector3(72f, 21f, 72f), pierS + new Vector3(16f, 5f, 18f), 50f, 0.85f);
            yield return Shot(dir, "39_harbor_pier_smallmap.png");
            Vector2 fpS2 = ArchipelagoWorld.ActiveFreighterPos;
            Vector3 fpS = new Vector3(fpS2.x, 0f, fpS2.y);
            yield return HoldCam(fpS + new Vector3(45f, 20f, -38f), fpS + Vector3.up * 8f, 48f, 0.85f);
            yield return Shot(dir, "40_freighter_smallmap.png");
            _showcaseCam = false;

            // 10. Settings modal (from Home) & Pause modal (in mission)
            ReturnToHome();
            yield return new WaitForSecondsRealtime(0.6f);
            _hud.DebugShowSettings(true);
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Shot(dir, "41_settings_modal.png");
            _hud.DebugShowSettings(false);
            _hud.DebugShowHelp(true);
            yield return new WaitForSecondsRealtime(0.7f);
            bool helpOk = _hud.HelpOpen;
            yield return Shot(dir, "41b_help_modal.png");
            _hud.DebugShowHelp(false);
            // Audio self-test: every SFX call + loop source status
            _audio.PlayClick(); _audio.PlayFoghorn(false); _audio.PlayCollision(0.6f); _audio.PlayRadioChirp();
            _audio.PlayRescueSuccess(); _audio.PlayFlareLaunch(); _audio.PlayThunder();
            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            AudioSource[] sources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
            int playing = 0;
            for (int i = 0; i < sources.Length; i++) if (sources[i] != null && sources[i].isPlaying) playing++;
            bool audioOk = listeners.Length >= 1 && AudioListener.volume > 0.01f && playing >= 4 && _audio.SoundEnabled;
            report.AppendLine($"AUDIO ok={audioOk} listeners={listeners.Length} listenerVol={AudioListener.volume:0.0} playingSources={playing}/{sources.Length} enabled={_audio.SoundEnabled} vol={_audio.MasterVolume:0.00} | {_audio.Diagnostics}");
            allOk &= audioOk && helpOk;
            StartMissionInternal(0);
            yield return new WaitForSecondsRealtime(0.9f);
            TogglePause();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot(dir, "42_pause_modal.png");
            TogglePause();

            // 11. Collision smoke test
            float hullBefore = _physics.HullIntegrity;
            var rb = _vessel.GetComponent<Rigidbody>();
            _showcaseCam = true;
            Vector3 cpos = new Vector3(-42f, 1.7f, -36f);
            Quaternion crot = Quaternion.LookRotation(new Vector3(-1f, 0f, -1f));
            rb.position = cpos; rb.rotation = crot;
            _vessel.transform.SetPositionAndRotation(cpos, crot);
            Physics.SyncTransforms();
            rb.linearVelocity = new Vector3(-11f, 0f, -11f);
            rb.angularVelocity = Vector3.zero;
            float tCol = Time.realtimeSinceStartup + 2.2f;
            while (Time.realtimeSinceStartup < tCol)
            {
                _mainCam.transform.position = _vessel.transform.position + new Vector3(18f, 9f, 18f);
                _mainCam.transform.LookAt(_vessel.transform.position + Vector3.up * 2f);
                _mainCam.fieldOfView = 52f;
                yield return null;
            }
            _showcaseCam = false;
            string colTest = $"CollisionTest hull {hullBefore:0.#}->{_physics.HullIntegrity:0.#} lastImpact={_physics.LastImpactStrength:0.00} collider='{_physics.LastCollisionName}'";
            bool colOk = _physics.HullIntegrity < hullBefore && _physics.HullIntegrity > 0f;

            // 12. Full self-play functional suite (real button clicks, hotkeys, physics, audio, camera, weather, missions)
            yield return StartCoroutine(SelfPlayRoutine(dir, report));
            allOk &= _selfPlayAllOk;

            report.Insert(0, $"Unity {Application.unityVersion} | GPU: {SystemInfo.graphicsDeviceName} | API: {SystemInfo.graphicsDeviceType} | StormFPS: {avgFps:0.0} | Res: {Screen.width}x{Screen.height} | Mode: {Screen.fullScreenMode} | Sites: {bigSites} | Tiles: {ArchipelagoWorld.GetLargeIslandCount()} | {colTest} | CollisionOk={colOk} | SelfPlayOk={_selfPlayAllOk} | AllOk={allOk}\n");
            File.WriteAllText(logPath, report.ToString());
            yield return new WaitForSecondsRealtime(0.4f);
            Application.Quit(0);
        }

        private void WireHudEvents()
        {
            _hud.OnHomeExplore += StartExploreFromHome;
            _hud.OnHomeMissions += StartMissionsFromHome;
            _hud.OnHomeQuit += () => Application.Quit();
            _hud.OnSettingsChanged += ApplySettings;
            _hud.OnAnyButtonClick += () => { if (_audio != null) _audio.PlayClick(); };

            _hud.OnStartExploration += StartExplorationInternal;
            _hud.OnMapModeChanged += (large) =>
            {
                if (!_worldReady) return;
                SwitchMap(large);
            };
            _hud.OnStartMission += (idx) => StartMissionInternal(idx);

            _hud.OnSelectWeather += (wid) =>
            {
                if (!_worldReady) return;
                _weather.ApplyWeather(wid);
                _hud.RefreshStatusToggles(wid, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            };

            _hud.OnCycleCamera += () =>
            {
                _cameraRig.CycleMode();
                _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            };

            _hud.OnToggleLight += () =>
            {
                _vessel.SearchlightOn = !_vessel.SearchlightOn;
                _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            };

            _hud.OnToggleAudio += () =>
            {
                bool next = !_audio.SoundEnabled;
                if (next && GameSettings.AudioPreset == 0)
                {
                    GameSettings.AudioPreset = 3;
                    GameSettings.Save();
                }
                _audio.SetMasterVolume(GameSettings.AudioVolume);
                _audio.SetEnabled(next);
                _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            };

            _hud.OnTogglePause += TogglePause;

            _hud.OnRestartMission += () =>
            {
                _endShown = false;
                Time.timeScale = 1f;
                _physics.ResetToSpawn();
                if (_cameraRig != null) _cameraRig.SnapNextFrame();
                int idx = _isLargeMap ? 4 : _missions.CurrentMissionIndex;
                _missions.StartMission(idx);
                _hud.SetActivePhase(GamePhase.Playing, _weather.CurrentPreset.Id);
                _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
                _hud.ShowToast("已重新開始目前任務", 2.5f);
            };

            _hud.OnReturnTitle += ReturnToHome;
        }

        private void TogglePause()
        {
            if (_missions.Phase == GamePhase.Playing)
            {
                _missions.SetPaused(true);
                Time.timeScale = 0f;
                _hud.SetActivePhase(GamePhase.Paused, _weather.CurrentPreset.Id);
                _audio.UpdateParams(0f, 0f, _weather.CurrentPreset.WindStrength, _weather.CurrentPreset.RainIntensity, false, false);
            }
            else if (_missions.Phase == GamePhase.Paused)
            {
                _missions.SetPaused(false);
                Time.timeScale = 1f;
                _hud.SetActivePhase(GamePhase.Playing, _weather.CurrentPreset.Id);
            }
        }

        private void FixedUpdate()
        {
            if (!_worldReady || _missions.Phase == GamePhase.Paused || _missions.Phase == GamePhase.Home) return;
            bool control = _missions.Phase == GamePhase.Playing;
            bool boost = control && GameInput.BoostHeld();
            _physics.SimulateStep(_simTime, Time.fixedDeltaTime, _weather.CurrentPreset, control, boost);
        }

        private void Update()
        {
            // Home page: 3D world not loaded yet — keep gentle ocean ambience playing
            if (!_worldReady)
            {
                _audio.UpdateParams(0f, 0f, 0.55f, 0f, false, false);
                if (_hud != null && GameInput.WasPressed(Key.Escape))
                {
                    if (_hud.HelpOpen) _hud.ShowHelp(false);
                    else if (_hud.SettingsOpen) _hud.ShowSettings(false);
                }
                return;
            }

            HandleHotkeys();

            if (_missions.Phase == GamePhase.Paused) return;
            if (_missions.Phase == GamePhase.Home)
            {
                _audio.UpdateParams(0f, 0f, 0.55f, 0f, false, false);
                return;
            }
            float dt = Time.deltaTime;
            _simTime += dt;

            if (_echoTimer > 0f)
            {
                _echoTimer -= dt;
                if (_echoTimer <= 0f) _audio.PlayFoghorn(true);
            }

            _weather.Tick(dt, _mainCam.transform);
            _vessel.Tick(_simTime, dt, _physics.ForwardSpeed, _weather.CurrentPreset);
            _targets.Tick(_simTime, dt, _weather.CurrentPreset);
            _world.Tick(
                _simTime, dt, _weather.CurrentPreset,
                _vessel.transform.position,
                _vessel.SpotWorldPos, _vessel.SpotWorldDir, _vessel.SpotShaderIntensity,
                _targets.BrightestFlarePos, _targets.BrightestFlareIntensity,
                _missions.ReturningToHarbor);
            if (_world.OceanMat != null)
            {
                Vector3 fwd = _vessel.transform.forward;
                _world.OceanMat.SetVector("_BoatDir", new Vector4(fwd.x, 0f, fwd.z, 0f));
                _world.OceanMat.SetFloat("_WakePower", Mathf.Clamp01(Mathf.Abs(_physics.ForwardSpeed) / 11f));
            }
            _exploration.Tick(_simTime, dt, _weather.CurrentPreset, _vessel.transform.position, _audio, _missions);

            // World-place ambience: gull cries near any island shoreline + distant lighthouse foghorn
            Vector3 bp = _vessel.transform.position;
            float gullProx = 0f;
            for (int d = 0; d < 8; d++)
            {
                float ang = d * 0.7854f;
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                for (int ri = 0; ri < 3; ri++)
                {
                    float rr = 35f + ri * 65f;
                    if (ArchipelagoWorld.GetTerrainHeight(bp.x + ca * rr, bp.z + sa * rr) > 1.5f)
                        gullProx = Mathf.Max(gullProx, 1f - rr / 230f);
                }
            }
            _audio.SetGullProximity(Mathf.Clamp01(gullProx));
            if (_lighthouseHornTimer > 0f) _lighthouseHornTimer -= dt;
            float dLh = Vector2.Distance(new Vector2(bp.x, bp.z), ArchipelagoWorld.ActiveLighthousePos);
            if (_missions.Phase == GamePhase.Playing && dLh < 540f && _lighthouseHornTimer <= 0f && _echoTimer <= 0f)
            {
                _audio.PlayFoghorn(true);
                _lighthouseHornTimer = 27f;
            }

            _missions.Tick(dt, _physics);
            if (!_showcaseCam) _cameraRig.Tick(dt, _vessel, _physics, _missions.Phase == GamePhase.Title);

            _audio.UpdateParams(
                _physics.Throttle, _physics.ForwardSpeed,
                _weather.CurrentPreset.WindStrength, _weather.CurrentPreset.RainIntensity,
                _missions.WinchActive, _missions.Phase == GamePhase.Playing);

            if ((_missions.Phase == GamePhase.Victory || _missions.Phase == GamePhase.Failed) && !_endShown)
            {
                _endShown = true;
                _hud.ShowEndScreen(_missions, _physics);
                _hud.SetActivePhase(_missions.Phase, _weather.CurrentPreset.Id);
            }

            _hud.UpdateHUD(dt, _physics, _missions, _targets, _weather, _mainCam, _exploration);
        }

        private void HandleHotkeys()
        {
            if (_hud.HelpOpen)
            {
                if (GameInput.WasPressed(Key.Escape)) _hud.ShowHelp(false);
                return;
            }
            if (_hud.SettingsOpen)
            {
                if (GameInput.WasPressed(Key.Escape)) { _hud.ShowSettings(false); ApplySettings(); }
                return;
            }
            if (GameInput.WasPressed(Key.F1)) { _hud.ShowHelp(!_hud.HelpOpen); return; }
            if (GameInput.WasPressed(Key.Digit1)) { _weather.ApplyWeather(WeatherId.Dawn); _hud.RefreshStatusToggles(WeatherId.Dawn, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled); }
            if (GameInput.WasPressed(Key.Digit2)) { _weather.ApplyWeather(WeatherId.Fog); _hud.RefreshStatusToggles(WeatherId.Fog, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled); }
            if (GameInput.WasPressed(Key.Digit3)) { _weather.ApplyWeather(WeatherId.Storm); _hud.RefreshStatusToggles(WeatherId.Storm, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled); }

            if (_missions.Phase == GamePhase.Title || _missions.Phase == GamePhase.Home)
            {
                if (_missions.Phase == GamePhase.Title && GameInput.WasPressed(Key.Escape)) ReturnToHome();
                return;
            }

            if (GameInput.WasPressed(Key.R)) { _hud.RestartRequested(); }
            if (GameInput.WasPressed(Key.Escape) || GameInput.WasPressed(Key.P)) TogglePause();
            if (_missions.Phase != GamePhase.Playing) return;

            if (GameInput.WasPressed(Key.C))
            {
                _cameraRig.CycleMode();
                _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            }
            if (GameInput.WasPressed(Key.F))
            {
                _vessel.SearchlightOn = !_vessel.SearchlightOn;
                _hud.RefreshStatusToggles(_weather.CurrentPreset.Id, _cameraRig.Mode, _vessel.SearchlightOn, _audio.SoundEnabled);
            }
            if (GameInput.WasPressed(Key.H))
            {
                _audio.PlayFoghorn(false);
                float distToLH = Vector2.Distance(
                    new Vector2(_vessel.transform.position.x, _vessel.transform.position.z),
                    ArchipelagoWorld.ActiveLighthousePos);
                if (distToLH < 290f) _echoTimer = 2.0f + distToLH * 0.004f;
            }
        }
    }
}
