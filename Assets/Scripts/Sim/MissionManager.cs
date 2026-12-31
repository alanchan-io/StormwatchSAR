using Stormwatch.Core;
using Stormwatch.World;
using UnityEngine;

namespace Stormwatch.Sim
{
    public enum GamePhase
    {
        Home,
        Title,
        Playing,
        Paused,
        Victory,
        Failed
    }

    public class MissionManager : MonoBehaviour
    {
        public GamePhase Phase { get; private set; } = GamePhase.Home;
        public MissionDef CurrentMission { get; private set; }
        public int CurrentMissionIndex { get; private set; } = 0;
        public int RescuedCount { get; private set; }
        public int TotalTargets => CurrentMission.Targets != null ? CurrentMission.Targets.Length : 0;
        public bool ReturningToHarbor { get; private set; }
        public float ElapsedTime { get; private set; }
        public float BestTimeSeconds { get; private set; }
        public bool WinchActive { get; private set; }
        public float WinchProgress { get; private set; }
        public string WinchLabel { get; private set; } = "";
        public string RadioMessage { get; private set; } = "";
        public float RadioTimer { get; private set; }
        public string FailReason { get; private set; } = "";

        private RescueTargets _targets;
        private MaritimeAudio _audio;

        public void Initialize(RescueTargets targets, MaritimeAudio audio)
        {
            _targets = targets;
            _audio = audio;
            CurrentMission = GameConstants.Missions[0];
        }

        public void StartMission(int index)
        {
            CurrentMissionIndex = Mathf.Clamp(index, 0, GameConstants.Missions.Length - 1);
            CurrentMission = GameConstants.Missions[CurrentMissionIndex];
            _targets.SpawnMissionTargets(CurrentMission);
            Phase = GamePhase.Playing;
            RescuedCount = 0;
            ReturningToHarbor = false;
            ElapsedTime = 0f;
            WinchActive = false;
            WinchProgress = 0f;
            FailReason = "";
            BestTimeSeconds = PlayerPrefs.GetFloat("best_" + CurrentMission.Id, 0f);
            ShowRadio(CurrentMission.IntroRadio, 7.5f);
        }

        public void ReturnToTitle()
        {
            Phase = GamePhase.Title;
            WinchActive = false;
            WinchProgress = 0f;
            _targets.ClearTargets();
        }

        public void ReturnToHome()
        {
            Phase = GamePhase.Home;
            WinchActive = false;
            WinchProgress = 0f;
            _targets.ClearTargets();
        }

        public void SetPaused(bool paused)
        {
            if (Phase == GamePhase.Playing && paused) Phase = GamePhase.Paused;
            else if (Phase == GamePhase.Paused && !paused) Phase = GamePhase.Playing;
        }

        public void ShowRadio(string msg, float duration = 5.5f)
        {
            RadioMessage = msg;
            RadioTimer = duration;
            if (_audio != null) _audio.PlayRadioChirp();
        }

        public void CompleteExploration()
        {
            if (Phase != GamePhase.Playing) return;
            Phase = GamePhase.Victory;
            if (BestTimeSeconds <= 0f || ElapsedTime < BestTimeSeconds)
            {
                BestTimeSeconds = ElapsedTime;
                PlayerPrefs.SetFloat("best_" + CurrentMission.Id, ElapsedTime);
                PlayerPrefs.Save();
            }
        }

        public void Tick(float dt, VesselPhysics physics)
        {
            if (RadioTimer > 0f) RadioTimer -= dt;
            if (Phase != GamePhase.Playing) return;

            ElapsedTime += dt;
            WinchActive = false;

            if (physics.HullIntegrity <= 0f)
            {
                Phase = GamePhase.Failed;
                FailReason = "船體嚴重受損進水，本次搜救任務中止。";
                return;
            }

            if (!CurrentMission.IsFreeSail && CurrentMission.TimeLimit > 0f && ElapsedTime >= CurrentMission.TimeLimit)
            {
                Phase = GamePhase.Failed;
                FailReason = "黃金搜救時間已耗盡，海象持續惡化。";
                return;
            }

            Vector3 bp = physics.transform.position;

            // Phase 1: locate and winch rescue targets
            if (!ReturningToHarbor)
            {
                RescueTargetItem active = null;
                float bestDist = float.MaxValue;
                for (int i = 0; i < _targets.Items.Count; i++)
                {
                    var item = _targets.Items[i];
                    if (item.Rescued) continue;
                    float rad = item.Def.Kind == "freighter" ? 27f : 19f;
                    float d = Vector2.Distance(new Vector2(bp.x, bp.z), new Vector2(item.Def.X, item.Def.Z));
                    if (d < rad && d < bestDist)
                    {
                        bestDist = d;
                        active = item;
                    }
                    else
                    {
                        item.Progress = Mathf.Max(0f, item.Progress - dt * 0.35f);
                    }
                }

                if (active != null)
                {
                    WinchActive = true;
                    WinchLabel = active.Def.Kind == "beacon" ? "正在回收黑匣信標…" : $"正在救援 {active.Def.Label}…";
                    active.Progress = Mathf.Min(1f, active.Progress + dt * 0.42f);
                    WinchProgress = active.Progress;

                    if (active.Progress >= 1f)
                    {
                        active.Rescued = true;
                        if (active.Root != null) active.Root.gameObject.SetActive(false);
                        RescuedCount++;
                        if (_audio != null) _audio.PlayRescueSuccess();

                        if (RescuedCount >= TotalTargets)
                        {
                            if (CurrentMission.IsFreeSail)
                            {
                                ShowRadio("自由模式信標已全數巡檢完畢！可繼續巡航或切換海象體驗。", 6f);
                            }
                            else
                            {
                                ReturningToHarbor = true;
                                ShowRadio($"全員登船！({RescuedCount}/{TotalTargets}) 請循著綠色信標返回搜救母港泊位！", 7f);
                            }
                        }
                        else
                        {
                            ShowRadio($"已成功救援 {active.Def.Label}（{RescuedCount}/{TotalTargets}），繼續搜尋下一目標！", 5f);
                        }
                    }
                }
            }
            else
            {
                // Phase 2: return safely to harbor dock zone
                float hd = Vector2.Distance(new Vector2(bp.x, bp.z), ArchipelagoWorld.ActiveDropoffPos);
                if (hd < GameConstants.DropoffRadius + 4f)
                {
                    WinchActive = true;
                    WinchLabel = "正在靠泊母港移交獲救船員…";
                    WinchProgress = Mathf.Min(1f, WinchProgress + dt * 0.55f);
                    if (WinchProgress >= 1f)
                    {
                        Phase = GamePhase.Victory;
                        if (BestTimeSeconds <= 0f || ElapsedTime < BestTimeSeconds)
                        {
                            BestTimeSeconds = ElapsedTime;
                            PlayerPrefs.SetFloat("best_" + CurrentMission.Id, ElapsedTime);
                            PlayerPrefs.Save();
                        }
                        if (_audio != null) _audio.PlayRescueSuccess();
                    }
                }
                else
                {
                    WinchProgress = Mathf.Max(0f, WinchProgress - dt * 0.5f);
                }
            }
        }
    }
}
