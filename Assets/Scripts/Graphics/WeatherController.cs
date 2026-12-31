using Stormwatch.Core;
using Stormwatch.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stormwatch.Graphics
{
    /// <summary>
    /// Controls the photoreal 4K HDRI skybox (Stormwatch/PhotorealSky), Directional sun/moon light,
    /// URP Post-Processing Volume (ACES, Bloom, Color Adjustments, Vignette, Film Grain),
    /// ReflectionProbe, exponential fog, dynamic storm lightning, and camera-anchored 3D rain streaks.
    /// </summary>
    public class WeatherController : MonoBehaviour
    {
        public WeatherPreset CurrentPreset { get; private set; }
        public float LightningLevel { get; private set; }
        public float SkyExposure { get; private set; }
        public float SunIntensity => _sunLight != null ? _sunLight.intensity : 0f;
        public Color SunColor => _sunLight != null ? _sunLight.color : Color.white;

        private Material _skyMat;
        private Light _sunLight;
        private Material _oceanMat;
        private Material _rockMat;
        private ReflectionProbe _probe;
        private Volume _postVolume;
        private ColorAdjustments _colorAdj;
        private WhiteBalance _whiteBalance;
        private Bloom _bloom;
        private Vignette _vignette;
        private FilmGrain _filmGrain;
        private ParticleSystem _rainPS;
        private ParticleSystem.EmissionModule _rainEmit;
        private MaritimeAudio _audio;

        private float _lightningTimer = 6f;
        private float _thunderDelay = -1f;
        private float _skyTime;
        private Color _activeFogColor;

        private struct SkyConfig
        {
            public string Tex;
            public float TexSunAzDeg;
            public float Exposure;
            public Color Tint;
            public Color SunGlow;
            public float CloudOpacity;
            public Color CloudColor;
            public float CloudScale;
            public float CloudDrift;
            public float Saturation;
            public float Contrast;
            public float HorizonFog;
            public float SunGlowStrength;
            public Color FogColor;
        }

        private static SkyConfig GetSkyConfig(WeatherId id)
        {
            switch (id)
            {
                case WeatherId.Fog:
                    // CC0 HDRI: kloofendal_overcast_puresky (4K) + moving mist scud
                    return new SkyConfig
                    {
                        Tex = "Textures/sky/sky_fog",
                        TexSunAzDeg = 29.5f,
                        Exposure = 0.70f,
                        Tint = new Color(0.82f, 0.88f, 0.95f, 1f),
                        SunGlow = new Color(0.80f, 0.86f, 0.90f, 1f),
                        CloudOpacity = 0.34f,
                        CloudColor = new Color(0.60f, 0.66f, 0.72f, 1f),
                        CloudScale = 1.05f,
                        CloudDrift = 0.022f,
                        Saturation = 0.86f,
                        Contrast = 1.02f,
                        HorizonFog = 0.94f,
                        SunGlowStrength = 0.10f,
                        FogColor = new Color(0.46f, 0.52f, 0.58f, 1f),
                    };
                case WeatherId.Storm:
                    // CC0 HDRI: qwantani_moonrise_puresky (4K moonlit clouds) — heavily darkened & covered for true midnight gale
                    return new SkyConfig
                    {
                        Tex = "Textures/sky/sky_storm",
                        TexSunAzDeg = 35.9f,
                        Exposure = 0.085f,
                        Tint = new Color(0.26f, 0.36f, 0.60f, 1f),
                        SunGlow = new Color(0.10f, 0.16f, 0.30f, 1f),
                        CloudOpacity = 0.80f,
                        CloudColor = new Color(0.018f, 0.028f, 0.052f, 1f),
                        CloudScale = 0.90f,
                        CloudDrift = 0.055f,
                        Saturation = 0.72f,
                        Contrast = 1.02f,
                        HorizonFog = 0.99f,
                        SunGlowStrength = 0.07f,
                        FogColor = new Color(0.014f, 0.026f, 0.050f, 1f),
                    };
                default:
                    // CC0 HDRI: qwantani_dawn_puresky (4K golden sunrise over calm sea)
                    return new SkyConfig
                    {
                        Tex = "Textures/sky/sky_dawn",
                        TexSunAzDeg = 34.5f,
                        Exposure = 0.28f,
                        Tint = new Color(1.0f, 0.93f, 0.86f, 1f),
                        SunGlow = new Color(1.00f, 0.82f, 0.56f, 1f),
                        CloudOpacity = 0.0f,
                        CloudColor = new Color(0.96f, 0.76f, 0.60f, 1f),
                        CloudScale = 1.2f,
                        CloudDrift = 0.012f,
                        Saturation = 1.08f,
                        Contrast = 1.05f,
                        HorizonFog = 0.86f,
                        SunGlowStrength = 0.17f,
                        FogColor = new Color(0.86f, 0.70f, 0.56f, 1f),
                    };
            }
        }

        public void Initialize(Material oceanMat, Material rockMat, MaritimeAudio audio)
        {
            _oceanMat = oceanMat;
            _rockMat = rockMat;
            _audio = audio;

            // Photoreal HDRI Skybox
            Shader skyShader = Shader.Find("Stormwatch/PhotorealSky");
            if (skyShader == null) skyShader = Shader.Find("Stormwatch/AtmosphericSky");
            if (skyShader != null)
            {
                _skyMat = new Material(skyShader);
                RenderSettings.skybox = _skyMat;
            }

            // Main directional sun/moon light with soft cascaded shadows
            GameObject sunGo = new GameObject("SunLight");
            sunGo.transform.SetParent(transform, false);
            _sunLight = sunGo.AddComponent<Light>();
            _sunLight.type = LightType.Directional;
            _sunLight.shadows = LightShadows.Soft;
            _sunLight.shadowStrength = 0.9f;
            _sunLight.shadowNormalBias = 0.4f;
            _sunLight.shadowBias = 0.04f;
            RenderSettings.sun = _sunLight;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            // Global Post-Processing Volume (ACES Filmic + Bloom + Color Grading + Vignette + subtle grain)
            GameObject volGo = new GameObject("GlobalPostVolume");
            volGo.transform.SetParent(transform, false);
            _postVolume = volGo.AddComponent<Volume>();
            _postVolume.isGlobal = true;
            _postVolume.priority = 10f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _postVolume.profile = profile;

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            _bloom = profile.Add<Bloom>(true);
            _bloom.active = true;
            _bloom.intensity.Override(0.32f);
            _bloom.threshold.Override(1.0f);
            _bloom.scatter.Override(0.64f);

            _colorAdj = profile.Add<ColorAdjustments>(true);
            _colorAdj.postExposure.Override(0.05f);
            _colorAdj.contrast.Override(8f);
            _colorAdj.saturation.Override(4f);

            _whiteBalance = profile.Add<WhiteBalance>(true);
            _whiteBalance.temperature.Override(0f);
            _whiteBalance.tint.Override(0f);

            _vignette = profile.Add<Vignette>(true);
            _vignette.intensity.Override(0.25f);
            _vignette.smoothness.Override(0.46f);

            _filmGrain = profile.Add<FilmGrain>(true);
            _filmGrain.type.Override(FilmGrainLookup.Thin1);
            _filmGrain.intensity.Override(0.12f);
            _filmGrain.response.Override(0.8f);

            // Real-time ReflectionProbe capturing the HDRI sky & ocean horizon for PBR specular
            GameObject probeGo = new GameObject("GlobalEnvProbe");
            probeGo.transform.SetParent(transform, false);
            probeGo.transform.position = new Vector3(0f, 35f, 0f);
            _probe = probeGo.AddComponent<ReflectionProbe>();
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            _probe.resolution = 512;
            _probe.size = new Vector3(1600f, 600f, 1600f);
            _probe.clearFlags = ReflectionProbeClearFlags.Skybox;

            BuildRainSystem();
            ApplyWeather(WeatherId.Dawn);
        }

        private void BuildRainSystem()
        {
            GameObject rainGo = new GameObject("StormRain");
            rainGo.transform.SetParent(transform, false);
            _rainPS = rainGo.AddComponent<ParticleSystem>();
            var main = _rainPS.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 2400;
            main.startLifetime = 1.05f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.08f);
            main.startColor = new Color(0.78f, 0.87f, 0.96f, 0.42f);

            var shape = _rainPS.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(72f, 4f, 72f);

            var vel = _rainPS.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = -8.5f;
            vel.y = -34f;
            vel.z = -4.2f;

            _rainEmit = _rainPS.emission;
            _rainEmit.rateOverTime = 0f;

            var psr = rainGo.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.065f;
            psr.lengthScale = 1.8f;
            Shader s = Shader.Find("Stormwatch/SoftAdditive");
            var rMat = new Material(s != null ? s : Shader.Find("Sprites/Default"));
            rMat.SetTexture("_BaseMap", ProceduralTextures.SoftSprite);
            rMat.SetColor("_Color", new Color(0.84f, 0.91f, 0.98f, 0.52f));
            psr.material = rMat;
        }

        public void ApplyWeather(WeatherId id)
        {
            WeatherPreset p = GameConstants.Weathers[(int)id];
            CurrentPreset = p;

            _sunLight.color = p.SunColor;
            _sunLight.intensity = p.SunIntensity;
            _sunLight.transform.rotation = Quaternion.LookRotation(-p.SunDir);

            SkyConfig sc = GetSkyConfig(id);
            SkyExposure = sc.Exposure;
            _activeFogColor = sc.FogColor;
            Shader.SetGlobalFloat("_GlobalWindScale", p.WindStrength);

            RenderSettings.ambientSkyColor = p.HemiSky * p.HemiIntensity;
            RenderSettings.ambientEquatorColor = Color.Lerp(p.SkyHorizon, p.HemiSky, 0.5f) * p.HemiIntensity * 0.85f;
            RenderSettings.ambientGroundColor = p.HemiGround * p.HemiIntensity;
            RenderSettings.fogColor = sc.FogColor;
            RenderSettings.fogDensity = p.FogDensity * 0.72f * ArchipelagoWorld.FogScale;

            if (_skyMat != null)
            {
                if (_skyMat.HasProperty("_MainTex"))
                {
                    var skyTex = TextureBank.LoadTex(sc.Tex);
                    if (skyTex != null) _skyMat.SetTexture("_MainTex", skyTex);
                }
                if (_skyMat.HasProperty("_Rotation"))
                {
                    // Rotate HDRI panorama so its baked sun/moon azimuth aligns with the directional light.
                    float lightAz = Mathf.Atan2(p.SunDir.z, p.SunDir.x) * Mathf.Rad2Deg;
                    float rot = sc.TexSunAzDeg - lightAz;
                    _skyMat.SetFloat("_Rotation", rot);
                }
                if (_skyMat.HasProperty("_Exposure")) _skyMat.SetFloat("_Exposure", sc.Exposure);
                if (_skyMat.HasProperty("_Tint")) _skyMat.SetColor("_Tint", sc.Tint);
                if (_skyMat.HasProperty("_SunDir")) _skyMat.SetVector("_SunDir", p.SunDir);
                if (_skyMat.HasProperty("_SunGlowColor")) _skyMat.SetColor("_SunGlowColor", p.SunGlow);
                if (_skyMat.HasProperty("_SunGlowStrength")) _skyMat.SetFloat("_SunGlowStrength", sc.SunGlowStrength);
                if (_skyMat.HasProperty("_FogColor")) _skyMat.SetColor("_FogColor", sc.FogColor);
                if (_skyMat.HasProperty("_HorizonFog")) _skyMat.SetFloat("_HorizonFog", sc.HorizonFog);
                if (_skyMat.HasProperty("_CloudOpacity")) _skyMat.SetFloat("_CloudOpacity", sc.CloudOpacity);
                if (_skyMat.HasProperty("_CloudColor")) _skyMat.SetColor("_CloudColor", sc.CloudColor);
                if (_skyMat.HasProperty("_CloudScale")) _skyMat.SetFloat("_CloudScale", sc.CloudScale);
                if (_skyMat.HasProperty("_CloudDrift")) _skyMat.SetFloat("_CloudDrift", sc.CloudDrift);
                if (_skyMat.HasProperty("_Saturation")) _skyMat.SetFloat("_Saturation", sc.Saturation);
                if (_skyMat.HasProperty("_Contrast")) _skyMat.SetFloat("_Contrast", sc.Contrast);
                if (_skyMat.HasProperty("_Lightning")) _skyMat.SetFloat("_Lightning", 0f);
                // Legacy AtmosphericSky fallback properties
                if (_skyMat.HasProperty("_ZenithColor"))
                {
                    _skyMat.SetColor("_ZenithColor", p.SkyZenith);
                    _skyMat.SetColor("_MidColor", p.SkyMid);
                    _skyMat.SetColor("_HorizonColor", p.SkyHorizon);
                    _skyMat.SetColor("_CloudShadow", p.CloudShadow);
                    _skyMat.SetFloat("_CloudCover", p.CloudCover);
                    _skyMat.SetFloat("_StarVis", p.StarVisibility);
                }
            }

            if (_oceanMat != null)
            {
                _oceanMat.SetVector("_SunDir", p.SunDir);
                _oceanMat.SetColor("_SunColor", p.SunColor);
                _oceanMat.SetColor("_SkyZenith", p.SkyZenith);
                _oceanMat.SetColor("_SkyHorizon", p.SkyHorizon);
                _oceanMat.SetColor("_FogColor", sc.FogColor);
                _oceanMat.SetFloat("_FogDensity", p.FogDensity * ArchipelagoWorld.FogScale);
                _oceanMat.SetColor("_WaterDeep", p.WaterDeep);
                _oceanMat.SetColor("_WaterShallow", p.WaterShallow);
                _oceanMat.SetColor("_WaterScatter", p.WaterScatter);
                _oceanMat.SetColor("_FoamTint", p.FoamTint);
                _oceanMat.SetFloat("_WaveScale", p.WaveScale);
                _oceanMat.SetFloat("_SpeedScale", p.WaveSpeedScale);
                _oceanMat.SetFloat("_WindStrength", p.WindStrength);
                _oceanMat.SetFloat("_NormalStrength", id == WeatherId.Storm ? 0.62f : (id == WeatherId.Fog ? 0.36f : 0.34f));
            }

            if (_rockMat != null)
            {
                if (_rockMat.HasProperty("_SunDir")) _rockMat.SetVector("_SunDir", p.SunDir);
                if (_rockMat.HasProperty("_SunColor")) _rockMat.SetColor("_SunColor", p.SunColor);
                if (_rockMat.HasProperty("_AmbientSky")) _rockMat.SetColor("_AmbientSky", p.HemiSky * p.HemiIntensity);
                if (_rockMat.HasProperty("_AmbientGround")) _rockMat.SetColor("_AmbientGround", p.HemiGround * p.HemiIntensity);
                if (_rockMat.HasProperty("_FogColor")) _rockMat.SetColor("_FogColor", p.FogColor);
                if (_rockMat.HasProperty("_FogDensity")) _rockMat.SetFloat("_FogDensity", p.FogDensity);
            }

            if (_colorAdj != null)
            {
                _colorAdj.postExposure.Override(p.PostExposure);
                _colorAdj.saturation.Override(id == WeatherId.Dawn ? 6f : (id == WeatherId.Fog ? -6f : 0f));
                _colorAdj.contrast.Override(id == WeatherId.Fog ? 4f : 8f);
            }
            if (_whiteBalance != null)
            {
                _whiteBalance.temperature.Override(id == WeatherId.Dawn ? 6f : (id == WeatherId.Fog ? -6f : -8f));
            }
            if (_bloom != null)
            {
                _bloom.intensity.Override(p.BloomIntensity);
                _bloom.threshold.Override(p.BloomThreshold);
            }

            _rainEmit.rateOverTime = p.RainIntensity * 2150f;
            LightningLevel = 0f;
            _lightningTimer = 4.5f + Random.value * 5.5f;
            _thunderDelay = -1f;

            DynamicGI.UpdateEnvironment();
            if (_probe != null) _probe.RenderProbe();
            Shader.SetGlobalFloat("_GlobalWindScale", p.WindStrength);
        }

        public void RebindMaterials(Material oceanMat, Material rockMat)
        {
            _oceanMat = oceanMat;
            _rockMat = rockMat;
            ApplyWeather(CurrentPreset.Label != null ? CurrentPreset.Id : WeatherId.Dawn);
        }

        public void SetHighQuality(bool high)
        {
            if (_bloom != null) _bloom.active = high;
            if (_filmGrain != null) _filmGrain.active = high;
            _rainEmit.rateOverTime = CurrentPreset.RainIntensity * (high ? 2150f : 720f);
            if (_sunLight != null) _sunLight.shadows = high ? LightShadows.Soft : LightShadows.Hard;
        }

        public void Tick(float dt, Transform cameraTransform)
        {
            _skyTime += dt;
            if (_skyMat != null && _skyMat.HasProperty("_CloudTime")) _skyMat.SetFloat("_CloudTime", _skyTime);

            if (cameraTransform != null && _rainPS != null)
            {
                _rainPS.transform.position = cameraTransform.position + new Vector3(4f, 22f, 2f);
            }

            float flash = 0f;
            if (CurrentPreset.Lightning)
            {
                _lightningTimer -= dt;
                if (_lightningTimer <= 0f)
                {
                    LightningLevel = 0.95f + Random.value * 0.28f;
                    _lightningTimer = 7.5f + Random.value * 11f;
                    _thunderDelay = 0.45f + Random.value * 1.15f;
                }
                LightningLevel = Mathf.Max(0f, LightningLevel - dt * 2.7f);
                flash = (LightningLevel > 0.55f && Random.value > 0.55f) ? LightningLevel * 0.42f : LightningLevel;

                if (_thunderDelay > 0f)
                {
                    _thunderDelay -= dt;
                    if (_thunderDelay <= 0f && _audio != null)
                        _audio.PlayThunder();
                }

                _sunLight.intensity = CurrentPreset.SunIntensity + flash * 4.5f;
                RenderSettings.fogColor = Color.Lerp(_activeFogColor, new Color(0.62f, 0.72f, 0.88f), flash * 0.45f);
            }
            else
            {
                LightningLevel = 0f;
            }

            if (_skyMat != null && _skyMat.HasProperty("_Lightning")) _skyMat.SetFloat("_Lightning", flash);
            if (_oceanMat != null) _oceanMat.SetFloat("_Lightning", flash);
            if (_rockMat != null && _rockMat.HasProperty("_Lightning")) _rockMat.SetFloat("_Lightning", flash);
        }
    }
}
