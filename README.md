# 破浪救援 · Stormwatch SAR

Unity 6 (6000.6.3f1) URP 擬真海洋搜救與大航海探索遊戲。所有場景、HUD、海洋、天氣、船隻、燈塔、島嶼與音效均在執行時由 C# 程序化生成，無需手動配置場景。

> **下載一鍵遊玩（單一 EXE）**：見 [Releases](https://github.com/alanchan-io/StormwatchSAR/releases/tag/v1.0) — [StormwatchSAR_OneFile.exe](https://github.com/alanchan-io/StormwatchSAR/releases/download/v1.0/StormwatchSAR_OneFile.exe)（約 867 MiB／908.7 MB，雙擊後自動解壓到 `%LOCALAPPDATA%\StormwatchSAR\payload_v33\` 並啟動，無需安裝 Unity）。

![大航海圖航行](docs/screenshots/02_bigmap_sailing.jpg)

## 遊戲特色

| 項目 | 內容 |
| --- | --- |
| **7.2 km 開放海圖** | 129 座島嶼／海礁（森林、混合、沙漠三種生態，約 66% 森林、10% 沙漠），14,000 棵雲杉、11,000 叢草、5,200 灌木，90 m 區塊視錐＋距離剔除 |
| **100 個探索點** | 6 類沉船、4 座廢棄鑽油平台、8 處古塔／石陣遺跡、8 間高腳漁屋、10 個科研浮標、10 個漂流打撈箱、6 架失事水上飛機＋44 個程序生成點，具燈塔式橙色光柱、雷達光點、無線電廣播與進度紀錄 |
| **小地圖搜救任務** | 4 個經典關卡（破曉、濃霧、暴雨夜、自由巡航）：救援救生筏、黑匣信標、貨輪船員並返港 |
| **擬真海洋** | 8 層 Gerstner 波浪（C# 物理與 shader 同步）、即時平面倒影（Planar Reflection）、雙層法線波紋、海岸浪花、白色浪尖、Kelvin V 形尾流與螺旋槳泡沫 |
| **天氣系統** | 破曉／濃霧／暴雨午夜三種海象：4K CC0 HDRI 天空、動態烏雲、閃電雷聲、暴雨粒子、體積霧；暴雨午夜會真正壓暗天空、月光與環境光 |
| **搜救艇 104** | Catmull-Rom 船殼曲面、充氣 RIB 舷邊、橡膠護舷、2048px 專屬船殼貼圖、柚木甲板、皮椅、黃銅舷窗、雷達拱架、風速計、絞盤 A 型吊架、探照燈、9 點浮力物理 |
| **燈塔與場景** | 22 m 收分紅白鋼塔（1024×2048 風化鉚釘貼圖）、透明燈室＋Fresnel 透鏡、銅綠穹頂、管理員小屋（瓦頂、煙囪、太陽能板、霧號、無線電桅杆）、港口起重機、貨輪、浮標、海鷗 |
| **真實錄音音效** | 18 段 CC0／Freesound 真實錄音：深海湧浪、拍岸碎浪、暴風巨浪、大雨、風聲、海鷗、船用柴油怠速、高速舷外機、尾流、絞盤、霧笛、雷聲、金屬撞擊、信號彈、船鐘、對講機、按鈕 |
| **操作與提示** | 主選單／HUD／暫停畫面皆有操作說明（F1）；頂部「下一個目標」導引列顯示目標、距離與相對方向；首次出海教學橫幅；撞擊／船體危急提示 |
| **畫質與音效設定** | 畫質預設（低／中／高／超高）、水面反射、後處理、可視距離、FPS 上限、森林密度、音效音量 0–130%，即時套用並自動儲存 |
| **自動化自我測試** | 內建 `--gallery-dir` 模式：55 張全場景截圖＋43 項真實 UI 點擊／快捷鍵／物理／音效／任務流程自我測試 |

## 截圖

| | |
| --- | --- |
| ![主選單](docs/screenshots/01_home.jpg) | ![燈塔](docs/screenshots/03_lighthouse_day.jpg) |
| ![探索艇](docs/screenshots/08_vessel_bow.jpg) | ![暴雨午夜](docs/screenshots/07_storm_night.jpg) |
| ![鑽油平台](docs/screenshots/05_oilrig.jpg) | ![森林](docs/screenshots/06_forest.jpg) |
| ![說明](docs/screenshots/11_help_modal.jpg) | ![設定](docs/screenshots/12_settings_modal.jpg) |

## 操作

| 按鍵 | 功能 |
| --- | --- |
| `W / S` | 前進油門 / 後退 |
| `A / D` | 左舵 / 右舵 |
| `Shift` | 緊急全速 |
| `C` | 切換視角（追尾 → 艦橋第一人稱 → 電影 → 俯視） |
| `F` | 開關探照燈 |
| `Q / E` | 轉動探照燈 |
| `H` | 鳴笛霧笛（近燈塔有回聲） |
| `1 / 2 / 3` | 破曉 / 濃霧 / 暴雨午夜 |
| `R` | 重新開始目前任務 |
| `Esc / P` | 暫停 / 返回 |
| `F1` | 操作說明 |
| 滑鼠拖曳／滾輪 | 環視鏡頭／縮放 |

## 專案結構

```
Assets/
  Scripts/
    GameBootstrap.cs        啟動流程、地圖切換、畫質套用、自我測試
    Core/                   GameConstants、GameSettings、GameInput、MaritimeAudio、OceanMath…
    Graphics/               ProceduralMeshes、ProceduralTextures、TextureBank、WeatherController、PlanarReflection
    Sim/                    VesselPhysics（9 點浮力）、MissionManager、CameraRig
    UI/                     GameHUD、UIBtnFx
    World/                  ArchipelagoWorld、RescueVessel、RescueTargets、ExplorationSystem
  Shaders/                  GerstnerWaveOcean、PhotorealPBR、PhotorealSky、PhotorealFoliage、VolumetricBeam…
  Resources/
    Textures/               4K CC0 PBR 貼圖（rock_cliff、grass、sand、metal_plate、rescue_hull、lighthouse、ui…）
    Audio/                  18 段真實錄音 WAV（海洋、引擎、天氣、SFX）
  Editor/                   BuildStormwatch（Windows x64 建置）、PhotorealImportSettings
tools/                      Python 貼圖／音效生成與單一 EXE 打包腳本
docs/screenshots/           README 預覽截圖
```

## 建置

需要 **Unity 6000.6.3f1**（Windows x64 Build Support）與 Python 3（可選，用於重新生成素材／打包）。

```powershell
# 1) 建置 Windows 版（輸出至 Builds/StormwatchSAR）
Unity.exe -batchmode -nographics -projectPath . -executeMethod Stormwatch.Editor.BuildStormwatch.BuildWindows -logFile build_log.txt

# 2) 執行全場景截圖＋自我測試（55 張 PNG + unity_verify.log）
Builds\StormwatchSAR\StormwatchSAR.exe -screen-width 1600 -screen-height 900 -screen-fullscreen 0 --gallery-dir shots_test

# 3) 打包單一 EXE（需 .NET Framework 4 csc，輸出 StormwatchSAR_OneFile.exe）
python tools/pack_onefile.py
```

## 素材授權

- 音效：Freesound CC0 錄音（海浪、暴風、雨、風、海鷗、船引擎、尾流、絞盤、霧笛、雷、撞擊、信號彈、船鐘），經腳本裁切、交叉淡化與混音。
- 貼圖：CC0 PBR 貼圖集（ambientCG / Poly Haven 等）與專案內 Python 程序化生成貼圖（船殼、燈塔、樹葉）。
- 天空：CC0 4K HDRI（Poly Haven Pure Sky）。

## 授權

本專案程式碼以 MIT License 釋出；第三方 CC0 素材依其原始 CC0 授權。
