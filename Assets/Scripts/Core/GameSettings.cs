using UnityEngine;

namespace Stormwatch.Core
{
    /// <summary>Persistent user quality settings edited from the 畫質設定 page.</summary>
    public static class GameSettings
    {
        // 0 = 低, 1 = 中, 2 = 高, 3 = 超高
        public static int QualityPreset = 2;
        public static bool WaterReflection = true;
        public static bool HighQualityPost = true;
        // 0 = 近 (3000m), 1 = 中 (5000m), 2 = 遠 (7500m)
        public static int ViewDistance = 1;
        // 0 = 60 FPS, 1 = 120 FPS, 2 = 無限制
        public static int FpsLimit = 0;
        // 0 = 稀疏森林, 1 = 標準, 2 = 茂密 (large chart)
        public static int FoliagePreset = 1;
        // 0 = 靜音, 1 = 50%, 2 = 75%, 3 = 100%, 4 = 130%
        public static int AudioPreset = 3;

        public static void Load()
        {
            QualityPreset = Mathf.Clamp(PlayerPrefs.GetInt("set_quality", 2), 0, 3);
            WaterReflection = PlayerPrefs.GetInt("set_water_refl", 1) != 0;
            HighQualityPost = PlayerPrefs.GetInt("set_hq_post", 1) != 0;
            ViewDistance = Mathf.Clamp(PlayerPrefs.GetInt("set_view_dist", 1), 0, 2);
            FpsLimit = Mathf.Clamp(PlayerPrefs.GetInt("set_fps", 0), 0, 2);
            FoliagePreset = Mathf.Clamp(PlayerPrefs.GetInt("set_foliage", 1), 0, 2);
            AudioPreset = Mathf.Clamp(PlayerPrefs.GetInt("set_audio", 3), 0, 4);
        }

        public static void Save()
        {
            PlayerPrefs.SetInt("set_quality", QualityPreset);
            PlayerPrefs.SetInt("set_water_refl", WaterReflection ? 1 : 0);
            PlayerPrefs.SetInt("set_hq_post", HighQualityPost ? 1 : 0);
            PlayerPrefs.SetInt("set_view_dist", ViewDistance);
            PlayerPrefs.SetInt("set_fps", FpsLimit);
            PlayerPrefs.SetInt("set_foliage", FoliagePreset);
            PlayerPrefs.SetInt("set_audio", AudioPreset);
            PlayerPrefs.Save();
        }

        public static float AudioVolume
        {
            get
            {
                switch (AudioPreset)
                {
                    case 0: return 0f;
                    case 1: return 0.5f;
                    case 2: return 0.75f;
                    case 3: return 1f;
                    default: return 1.3f;
                }
            }
        }

        public static string AudioLabel
        {
            get
            {
                switch (AudioPreset)
                {
                    case 0: return "靜音";
                    case 1: return "50%";
                    case 2: return "75%";
                    case 3: return "100%";
                    default: return "130%";
                }
            }
        }

        public static float FarClip
        {
            get
            {
                float[] d = { 3600f, 5600f, 7800f };
                return d[ViewDistance];
            }
        }

        public static float CullDistanceScale
        {
            get
            {
                float[] s = { 0.62f, 0.85f, 1.08f };
                return s[ViewDistance];
            }
        }

        public static int TargetFps
        {
            get { return FpsLimit == 0 ? 60 : (FpsLimit == 1 ? 120 : -1); }
        }

        public static string QualityLabel
        {
            get
            {
                switch (QualityPreset)
                {
                    case 0: return "低";
                    case 1: return "中";
                    case 2: return "高";
                    default: return "超高";
                }
            }
        }

        public static string ViewDistLabel
        {
            get { return ViewDistance == 0 ? "近 3.6km" : (ViewDistance == 1 ? "中 5.6km" : "遠 7.8km"); }
        }

        public static string FpsLabel
        {
            get { return FpsLimit == 0 ? "60 FPS" : (FpsLimit == 1 ? "120 FPS" : "無限制"); }
        }

        public static string FoliageLabel
        {
            get { return FoliagePreset == 0 ? "稀疏" : (FoliagePreset == 1 ? "標準" : "茂密"); }
        }
    }
}
