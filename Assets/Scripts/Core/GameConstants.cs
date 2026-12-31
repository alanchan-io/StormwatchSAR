using UnityEngine;

namespace Stormwatch.Core
{
    public enum WeatherId
    {
        Dawn = 0,
        Fog = 1,
        Storm = 2
    }

    public struct WeatherPreset
    {
        public WeatherId Id;
        public string Label;
        public Vector3 SunDir;
        public Color SunColor;
        public float SunIntensity;
        public Color HemiSky;
        public Color HemiGround;
        public float HemiIntensity;
        public Color SkyZenith;
        public Color SkyMid;
        public Color SkyHorizon;
        public Color SunGlow;
        public Color CloudColor;
        public Color CloudShadow;
        public float CloudCover;
        public Color FogColor;
        public float FogDensity;
        public Color WaterDeep;
        public Color WaterShallow;
        public Color WaterScatter;
        public Color FoamTint;
        public float WaveScale;
        public float WaveSpeedScale;
        public float WindStrength;
        public float RainIntensity;
        public bool Lightning;
        public float PostExposure;
        public float BloomIntensity;
        public float BloomThreshold;
        public float BeaconBoost;
        public float SearchlightIntensity;
        public string WaveHeightLabel;
        public float StarVisibility;
        public bool IsNight;
    }

    public struct TargetDef
    {
        public string Id;
        public string Label;
        public string Kind; // "raft" | "beacon" | "freighter"
        public float X;
        public float Z;
        public float FlareInterval;
    }

    public struct MissionDef
    {
        public string Id;
        public string Code;
        public string Title;
        public WeatherId Weather;
        public float TimeLimit;
        public bool IsFreeSail;
        public string IntroRadio;
        public TargetDef[] Targets;
    }

    public struct BuoyDef
    {
        public float X;
        public float Z;
        public bool Starboard;
    }

    public static class GameConstants
    {
        public const float WorldHalf = 360f;
        public const float LargeWorldHalf = 3600f;
        public const float OceanInnerSize = 860f;
        public const float OceanOuterHalf = 1350f;
        public const int DepthTexSize = 512;
        public const int LargeDepthTexSize = 1024;
        public const float LargeOceanInnerSize = 2200f;
        public const float LargeOceanOuterHalf = 9500f;

        // Big-map anchor positions (harbor, lighthouse, wreck)
        public static readonly Vector2 LargeLighthousePos = new Vector2(-620f, -540f);
        public static readonly Vector2 LargePierOrigin = new Vector2(-430f, -370f);
        public static readonly Vector2 LargeDropoffPos = new Vector2(-350f, -300f);
        public static readonly Vector2 LargeFreighterPos = new Vector2(640f, 520f);
        public static readonly Vector2 LargeSpawnPos = new Vector2(-380f, -318f);
        public const float LargeSpawnYawDeg = 118f;

        public static readonly Vector2 PierOrigin = new Vector2(-46f, -26f);
        public const float PierAngle = 0.754f; // ~43 deg SE
        public const float PierLength = 36f;
        public const float PierWidth = 8.5f;

        public static readonly Vector2 DropoffPos = new Vector2(4f, 22f);
        public const float DropoffRadius = 20f;

        public static readonly Vector2 LighthousePos = new Vector2(-112f, -90f);
        public static readonly Vector2 FreighterPos = new Vector2(148f, 162f);
        public const float FreighterYawDeg = -44f;

        public static readonly Vector2 SpawnPos = new Vector2(24f, 42f);
        public const float SpawnYawDeg = 122f; // bow facing SE open bay while camera frames lighthouse behind

        public static readonly BuoyDef[] ChannelBuoys = new BuoyDef[]
        {
            new BuoyDef { X = 16f, Z = 6f, Starboard = true },
            new BuoyDef { X = -12f, Z = 54f, Starboard = false },
            new BuoyDef { X = 76f, Z = -64f, Starboard = true },
            new BuoyDef { X = 56f, Z = -132f, Starboard = false },
            new BuoyDef { X = 158f, Z = -12f, Starboard = true },
            new BuoyDef { X = -130f, Z = 122f, Starboard = false },
            new BuoyDef { X = 64f, Z = 138f, Starboard = true },
            new BuoyDef { X = -182f, Z = -32f, Starboard = false },
            new BuoyDef { X = 126f, Z = -134f, Starboard = true },
            new BuoyDef { X = -32f, Z = 142f, Starboard = false },
        };

        public static readonly WeatherPreset[] Weathers = new WeatherPreset[]
        {
            // 0: Golden Dawn Swell
            new WeatherPreset
            {
                Id = WeatherId.Dawn,
                Label = "破曉湧浪",
                SunDir = new Vector3(0.72f, 0.21f, -0.66f).normalized,
                SunColor = new Color(1.00f, 0.76f, 0.50f),
                SunIntensity = 3.2f,
                HemiSky = new Color(0.42f, 0.60f, 0.82f),
                HemiGround = new Color(0.12f, 0.17f, 0.22f),
                HemiIntensity = 0.96f,
                SkyZenith = new Color(0.07f, 0.19f, 0.38f),
                SkyMid = new Color(0.22f, 0.40f, 0.62f),
                SkyHorizon = new Color(0.94f, 0.58f, 0.36f),
                SunGlow = new Color(1.00f, 0.82f, 0.56f),
                CloudColor = new Color(0.96f, 0.76f, 0.60f),
                CloudShadow = new Color(0.20f, 0.28f, 0.40f),
                CloudCover = 0.48f,
                FogColor = new Color(0.64f, 0.53f, 0.45f),
                FogDensity = 0.00115f,
                WaterDeep = new Color(0.008f, 0.060f, 0.125f),
                WaterShallow = new Color(0.025f, 0.190f, 0.285f),
                WaterScatter = new Color(0.065f, 0.300f, 0.420f),
                FoamTint = new Color(0.92f, 0.94f, 0.96f),
                WaveScale = 0.92f,
                WaveSpeedScale = 0.94f,
                WindStrength = 0.58f,
                RainIntensity = 0.0f,
                Lightning = false,
                PostExposure = 0.0f,
                BloomIntensity = 0.20f,
                BloomThreshold = 1.22f,
                BeaconBoost = 0.85f,
                SearchlightIntensity = 1.0f,
                WaveHeightLabel = "1.8m",
                StarVisibility = 0.0f,
                IsNight = false,
            },
            // 1: Coastal Fog
            new WeatherPreset
            {
                Id = WeatherId.Fog,
                Label = "濃霧暗礁",
                SunDir = new Vector3(-0.45f, 0.35f, -0.82f).normalized,
                SunColor = new Color(0.80f, 0.86f, 0.90f),
                SunIntensity = 1.35f,
                HemiSky = new Color(0.44f, 0.51f, 0.56f),
                HemiGround = new Color(0.12f, 0.16f, 0.19f),
                HemiIntensity = 0.92f,
                SkyZenith = new Color(0.20f, 0.26f, 0.32f),
                SkyMid = new Color(0.36f, 0.42f, 0.47f),
                SkyHorizon = new Color(0.56f, 0.61f, 0.65f),
                SunGlow = new Color(0.82f, 0.86f, 0.90f),
                CloudColor = new Color(0.66f, 0.70f, 0.74f),
                CloudShadow = new Color(0.24f, 0.29f, 0.35f),
                CloudCover = 0.80f,
                FogColor = new Color(0.46f, 0.52f, 0.56f),
                FogDensity = 0.0046f,
                WaterDeep = new Color(0.020f, 0.058f, 0.092f),
                WaterShallow = new Color(0.048f, 0.150f, 0.205f),
                WaterScatter = new Color(0.090f, 0.245f, 0.320f),
                FoamTint = new Color(0.85f, 0.88f, 0.90f),
                WaveScale = 1.12f,
                WaveSpeedScale = 1.0f,
                WindStrength = 0.75f,
                RainIntensity = 0.26f,
                Lightning = false,
                PostExposure = -0.04f,
                BloomIntensity = 0.26f,
                BloomThreshold = 1.02f,
                BeaconBoost = 2.0f,
                SearchlightIntensity = 3.3f,
                WaveHeightLabel = "2.3m",
                StarVisibility = 0.0f,
                IsNight = false,
            },
            // 2: Night Gale Storm
            new WeatherPreset
            {
                Id = WeatherId.Storm,
                Label = "暴雨夜航",
                SunDir = new Vector3(-0.58f, 0.26f, -0.77f).normalized,
                SunColor = new Color(0.40f, 0.54f, 0.86f),
                SunIntensity = 0.28f,
                HemiSky = new Color(0.030f, 0.048f, 0.095f),
                HemiGround = new Color(0.007f, 0.012f, 0.026f),
                HemiIntensity = 0.55f,
                SkyZenith = new Color(0.004f, 0.010f, 0.026f),
                SkyMid = new Color(0.011f, 0.026f, 0.058f),
                SkyHorizon = new Color(0.028f, 0.052f, 0.098f),
                SunGlow = new Color(0.16f, 0.24f, 0.42f),
                CloudColor = new Color(0.030f, 0.045f, 0.078f),
                CloudShadow = new Color(0.008f, 0.014f, 0.028f),
                CloudCover = 0.94f,
                FogColor = new Color(0.014f, 0.026f, 0.050f),
                FogDensity = 0.0034f,
                WaterDeep = new Color(0.003f, 0.016f, 0.036f),
                WaterShallow = new Color(0.012f, 0.052f, 0.088f),
                WaterScatter = new Color(0.028f, 0.095f, 0.145f),
                FoamTint = new Color(0.44f, 0.52f, 0.62f),
                WaveScale = 1.56f,
                WaveSpeedScale = 1.18f,
                WindStrength = 1.32f,
                RainIntensity = 1.0f,
                Lightning = true,
                PostExposure = -0.18f,
                BloomIntensity = 0.34f,
                BloomThreshold = 0.95f,
                BeaconBoost = 2.6f,
                SearchlightIntensity = 5.6f,
                WaveHeightLabel = "3.9m",
                StarVisibility = 0.42f,
                IsNight = true,
            },
        };

        public static readonly MissionDef[] Missions = new MissionDef[]
        {
            new MissionDef
            {
                Id = "dawn-patrol",
                Code = "任務 I · 破曉湧浪",
                Title = "晨曦海灣巡弋",
                Weather = WeatherId.Dawn,
                TimeLimit = 240f,
                IsFreeSail = false,
                IntroRadio = "搜救艇 104，晨間漁船失聯，三艘救生筏漂流於灣區外圍。請立即出海救援並送返母港！",
                Targets = new TargetDef[]
                {
                    new TargetDef { Id = "t1", Label = "1 號橘色救生筏", Kind = "raft", X = 108f, Z = -16f, FlareInterval = 11f },
                    new TargetDef { Id = "t2", Label = "2 號救生筏", Kind = "raft", X = 176f, Z = -102f, FlareInterval = 13f },
                    new TargetDef { Id = "t3", Label = "3 號遇難船員浮筏", Kind = "raft", X = 26f, Z = 162f, FlareInterval = 10f },
                }
            },
            new MissionDef
            {
                Id = "fog-reef",
                Code = "任務 II · 濃霧暗礁",
                Title = "迷霧礁區搜救",
                Weather = WeatherId.Fog,
                TimeLimit = 300f,
                IsFreeSail = false,
                IntroRadio = "警報！北海濃霧驟起，暗礁區有多艘艇隻失聯。請開啟雷達與探照燈，避開淺礁尋回 4 名目標。",
                Targets = new TargetDef[]
                {
                    new TargetDef { Id = "f1", Label = "黑匣浮標信標", Kind = "beacon", X = 88f, Z = -96f, FlareInterval = 9f },
                    new TargetDef { Id = "f2", Label = "礁北救生筏", Kind = "raft", X = -10f, Z = -214f, FlareInterval = 10f },
                    new TargetDef { Id = "f3", Label = "東岬遇難船員", Kind = "raft", X = 248f, Z = -18f, FlareInterval = 11f },
                    new TargetDef { Id = "f4", Label = "西礁失聯艇員", Kind = "raft", X = -162f, Z = 128f, FlareInterval = 10f },
                }
            },
            new MissionDef
            {
                Id = "storm-mayday",
                Code = "任務 III · 暴雨夜航",
                Title = "夜嵐貨輪求救",
                Weather = WeatherId.Storm,
                TimeLimit = 360f,
                IsFreeSail = false,
                IntroRadio = "MAYDAY！貨輪 NORDHAVN 於東南海域傾斜進水，已施放紅色信號彈！風浪高達 3.8 公尺，務必尋回全員！",
                Targets = new TargetDef[]
                {
                    new TargetDef { Id = "s1", Label = "北側救生艇", Kind = "raft", X = 84f, Z = 96f, FlareInterval = 8f },
                    new TargetDef { Id = "s2", Label = "貨輪船艏浮筏", Kind = "raft", X = 186f, Z = 118f, FlareInterval = 7f },
                    new TargetDef { Id = "s3", Label = "遇難貨輪甲板組員", Kind = "freighter", X = 138f, Z = 196f, FlareInterval = 6f },
                    new TargetDef { Id = "s4", Label = "南暗礁求救者", Kind = "raft", X = -14f, Z = 224f, FlareInterval = 9f },
                    new TargetDef { Id = "s5", Label = "西航道漂流信標", Kind = "beacon", X = -168f, Z = 162f, FlareInterval = 10f },
                }
            },
            new MissionDef
            {
                Id = "free-sail",
                Code = "自由模式",
                Title = "自由巡航觀景",
                Weather = WeatherId.Dawn,
                TimeLimit = 0f,
                IsFreeSail = true,
                IntroRadio = "自由巡航模式已啟動。按 1／2／3 即時切換破曉、濃霧與暴雨夜航，按 C 切換艦橋視角體驗湧浪！",
                Targets = new TargetDef[]
                {
                    new TargetDef { Id = "x1", Label = "燈塔航道信標", Kind = "beacon", X = -18f, Z = -178f, FlareInterval = 14f },
                    new TargetDef { Id = "x2", Label = "貨輪殘骸浮標", Kind = "freighter", X = 138f, Z = 196f, FlareInterval = 12f },
                }
            },
            // 4: Big-map Exploration Mode (large open chart, exploration sites handled by ExplorationSystem)
            new MissionDef
            {
                Id = "exploration",
                Code = "大航海圖 · 自由探索",
                Title = "群島探索與打撈",
                Weather = WeatherId.Dawn,
                TimeLimit = 0f,
                IsFreeSail = true,
                IntroRadio = "探索艇 104，北方群島大航海圖已載入。海圖上標示多處沉船、廢棄鑽油台、古塔遺跡與科研浮標，請自由航行逐一探索！按 1／2／3 切換海象。",
                Targets = new TargetDef[0]
            },
        };
    }
}
