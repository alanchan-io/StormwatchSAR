using System.Collections.Generic;
using Stormwatch.Core;
using UnityEngine;

namespace Stormwatch.Graphics
{
    /// <summary>
    /// Loads CC0 PBR texture sets from Resources/Textures and builds photoreal URP materials
    /// using the custom Stormwatch/PhotorealPBR shader (GGX PBR, triplanar rock + grass, wet shore bands, emission).
    /// </summary>
    public static class TextureBank
    {
        private static readonly Dictionary<string, Texture2D> _texCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Material> _matCache = new Dictionary<string, Material>();

        public static Texture2D LoadTex(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (_texCache.TryGetValue(resourcePath, out var t) && t != null) return t;
            var loaded = Resources.Load<Texture2D>(resourcePath);
            if (loaded == null) Debug.LogWarning("[TextureBank] Missing texture: " + resourcePath);
            _texCache[resourcePath] = loaded;
            return loaded;
        }

        public static PBRTextureSet LoadSet(string folder)
        {
            return new PBRTextureSet
            {
                Albedo = LoadTex("Textures/" + folder + "/albedo"),
                Normal = LoadTex("Textures/" + folder + "/normal"),
                ARM = LoadTex("Textures/" + folder + "/arm"),
                Roughness = null,
            };
        }

        public static Material MakePBR(
            string cacheKey,
            string folder,
            Color tint,
            Vector2 uvScale,
            float normalScale = 1.0f,
            float metalScale = 1.0f,
            float smoothScale = 1.0f,
            float smoothBias = 0.0f,
            float aoStrength = 1.0f,
            float rimStrength = 0.0f,
            Color? emission = null,
            float emissionStrength = 0.0f,
            bool useARM = true,
            bool solidAlbedo = false)
        {
            if (_matCache.TryGetValue(cacheKey, out var cached) && cached != null) return cached;

            Shader sh = Shader.Find("Stormwatch/PhotorealPBR");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            var set = LoadSet(folder);
            if (set.Albedo != null) m.SetTexture("_BaseMap", set.Albedo);
            if (set.Normal != null) m.SetTexture("_NormalMap", set.Normal);
            if (set.ARM != null) m.SetTexture("_ARMMap", set.ARM);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_BaseMap"))
            {
                // Fallback if URP Lit was used
                m.SetColor("_BaseColor", tint);
                m.SetFloat("_Smoothness", Mathf.Clamp01((1f - 0.62f) * smoothScale + smoothBias));
            }
            if (m.HasProperty("_UVScale")) m.SetVector("_UVScale", new Vector4(uvScale.x, uvScale.y, 0, 0));
            if (m.HasProperty("_Triplanar")) m.SetFloat("_Triplanar", 0f);
            if (m.HasProperty("_UseARM")) m.SetFloat("_UseARM", useARM ? 1f : 0f);
            if (m.HasProperty("_SolidAlbedo")) m.SetFloat("_SolidAlbedo", solidAlbedo ? 1f : 0f);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", normalScale);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metalScale);
            if (m.HasProperty("_SmoothnessScale")) m.SetFloat("_SmoothnessScale", smoothScale);
            if (m.HasProperty("_SmoothnessBias")) m.SetFloat("_SmoothnessBias", smoothBias);
            if (m.HasProperty("_AOStrength")) m.SetFloat("_AOStrength", aoStrength);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", rimStrength);
            if (emission.HasValue)
            {
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
                if (m.HasProperty("_EmissionStrength")) m.SetFloat("_EmissionStrength", emissionStrength);
                if (m.HasProperty("_EmissionColor") && sh.name == "Universal Render Pipeline/Lit")
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission.Value * emissionStrength);
                }
            }
            _matCache[cacheKey] = m;
            return m;
        }

        public static Material MakeIslandMaterial()
        {
            return MakeIslandMaterial("island_photoreal_triplanar", "grass", new Color(1.36f, 1.28f, 1.18f, 1f), 0.24f, 3.2f, 8.6f);
        }

        /// <summary>Biome island material: lush forest (grass/moss top) or arid desert (sand top).</summary>
        public static Material MakeIslandMaterial(string key, string topFolder, Color tint, float topWorldScale, float grassMin, float grassMax)
        {
            if (_matCache.TryGetValue(key, out var cached) && cached != null) return cached;
            Shader sh = Shader.Find("Stormwatch/PhotorealPBR");
            if (sh == null) sh = Shader.Find("Stormwatch/IslandRock");
            var m = new Material(sh);
            if (sh.name != "Stormwatch/PhotorealPBR") return m;
            var rock = LoadSet("rock_cliff");
            var top = LoadSet(topFolder);
            m.SetTexture("_BaseMap", rock.Albedo);
            m.SetTexture("_NormalMap", rock.Normal);
            m.SetTexture("_ARMMap", rock.ARM);
            m.SetTexture("_TopMap", top.Albedo);
            m.SetTexture("_TopNormal", top.Normal);
            m.SetTexture("_TopARM", top.ARM);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Triplanar", 2f);
            m.SetFloat("_WorldScale", 0.085f);
            m.SetFloat("_TopWorldScale", topWorldScale);
            m.SetFloat("_NormalScale", 1.5f);
            m.SetFloat("_TopNormalScale", topFolder == "sand" ? 1.35f : 1.05f);
            m.SetFloat("_GrassHeightMin", grassMin);
            m.SetFloat("_GrassHeightMax", grassMax);
            m.SetFloat("_WetBandHeight", 4.6f);
            _matCache[key] = m;
            return m;
        }

        /// <summary>World-space triplanar PBR rock without island grass/wet logic (coastal boulders).</summary>
        public static Material MakeTriplanarRock(string cacheKey, string folder, Color tint, float worldScale, float normalScale = 1.25f, float aoStrength = 1.0f, float smoothScale = 1.0f, float smoothBias = 0.0f, float metalScale = 1.0f)
        {
            if (_matCache.TryGetValue(cacheKey, out var cached) && cached != null) return cached;
            Shader sh = Shader.Find("Stormwatch/PhotorealPBR");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            var set = LoadSet(folder);
            if (set.Albedo != null) m.SetTexture("_BaseMap", set.Albedo);
            if (set.Normal != null) m.SetTexture("_NormalMap", set.Normal);
            if (set.ARM != null) m.SetTexture("_ARMMap", set.ARM);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Triplanar")) m.SetFloat("_Triplanar", 1f);
            if (m.HasProperty("_WorldScale")) m.SetFloat("_WorldScale", worldScale);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", normalScale);
            if (m.HasProperty("_AOStrength")) m.SetFloat("_AOStrength", aoStrength);
            if (m.HasProperty("_SmoothnessScale")) m.SetFloat("_SmoothnessScale", smoothScale);
            if (m.HasProperty("_SmoothnessBias")) m.SetFloat("_SmoothnessBias", smoothBias);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metalScale);
            if (m.HasProperty("_UseARM")) m.SetFloat("_UseARM", 1f);
            _matCache[cacheKey] = m;
            return m;
        }

        /// <summary>
        /// Uniform physical texel-density triplanar PBR material.
        /// repeatsPerMeter is tiles per metre (e.g. 0.5 = 2 m tile, 0.8 = 1.25 m tile).
        /// objectSpace=false -> world-space (static architecture); true -> object-space (moving vessel).
        /// </summary>
        public static Material MakeTriplanar(
            string cacheKey,
            string folder,
            Color tint,
            float repeatsPerMeter,
            bool objectSpace,
            float normalScale = 1.0f,
            float metalScale = 1.0f,
            float smoothScale = 1.0f,
            float smoothBias = 0.02f,
            float aoStrength = 1.0f,
            float rimStrength = 0.0f,
            bool solidAlbedo = true,
            bool useARM = true,
            Color? emission = null,
            float emissionStrength = 0.0f)
        {
            if (_matCache.TryGetValue(cacheKey, out var cached) && cached != null) return cached;
            Shader sh = Shader.Find("Stormwatch/PhotorealPBR");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            var set = LoadSet(folder);
            if (set.Albedo != null) m.SetTexture("_BaseMap", set.Albedo);
            if (set.Normal != null) m.SetTexture("_NormalMap", set.Normal);
            if (set.ARM != null) m.SetTexture("_ARMMap", set.ARM);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Triplanar")) m.SetFloat("_Triplanar", objectSpace ? 4f : 3f);
            if (m.HasProperty("_WorldScale")) m.SetFloat("_WorldScale", repeatsPerMeter);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", normalScale);
            if (m.HasProperty("_UseARM")) m.SetFloat("_UseARM", useARM ? 1f : 0f);
            if (m.HasProperty("_SolidAlbedo")) m.SetFloat("_SolidAlbedo", solidAlbedo ? 1f : 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metalScale);
            if (m.HasProperty("_SmoothnessScale")) m.SetFloat("_SmoothnessScale", smoothScale);
            if (m.HasProperty("_SmoothnessBias")) m.SetFloat("_SmoothnessBias", smoothBias);
            if (m.HasProperty("_AOStrength")) m.SetFloat("_AOStrength", aoStrength);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", rimStrength);
            if (emission.HasValue)
            {
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission.Value);
                if (m.HasProperty("_EmissionStrength")) m.SetFloat("_EmissionStrength", emissionStrength);
            }
            _matCache[cacheKey] = m;
            return m;
        }

        public static Material MakeTriplanarStatic(string cacheKey, string folder, Color tint, float repeatsPerMeter, float normalScale = 1.0f, float metalScale = 1.0f, float smoothScale = 1.0f, float smoothBias = 0.02f, float aoStrength = 1.0f, float rimStrength = 0.0f, bool solidAlbedo = true, bool useARM = true)
        {
            return MakeTriplanar(cacheKey, folder, tint, repeatsPerMeter, false, normalScale, metalScale, smoothScale, smoothBias, aoStrength, rimStrength, solidAlbedo, useARM);
        }

        public static Material MakeTriplanarObject(string cacheKey, string folder, Color tint, float repeatsPerMeter, float normalScale = 1.0f, float metalScale = 1.0f, float smoothScale = 1.0f, float smoothBias = 0.02f, float aoStrength = 1.0f, float rimStrength = 0.0f, bool solidAlbedo = true, bool useARM = true)
        {
            return MakeTriplanar(cacheKey, folder, tint, repeatsPerMeter, true, normalScale, metalScale, smoothScale, smoothBias, aoStrength, rimStrength, solidAlbedo, useARM);
        }

        public static Material MakeFoliage(string cacheKey, string albedoPath, string normalPath, Color tint, float cutoff = 0.32f, float translucency = 0.55f, float wind = 0.22f, float normalScale = 1.1f, float smoothness = 0.16f, float shadeBoost = 0.22f)
        {
            if (_matCache.TryGetValue(cacheKey, out var cached) && cached != null) return cached;
            Shader sh = Shader.Find("Stormwatch/PhotorealFoliage");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            var alb = LoadTex(albedoPath);
            var nrm = LoadTex(normalPath);
            if (alb != null) m.SetTexture("_BaseMap", alb);
            if (nrm != null) m.SetTexture("_NormalMap", nrm);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", cutoff);
            if (m.HasProperty("_Translucency")) m.SetFloat("_Translucency", translucency);
            if (m.HasProperty("_WindStrength")) m.SetFloat("_WindStrength", wind);
            if (m.HasProperty("_NormalScale")) m.SetFloat("_NormalScale", normalScale);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_ShadeBoost")) m.SetFloat("_ShadeBoost", shadeBoost);
            _matCache[cacheKey] = m;
            return m;
        }

        public static Material MakeStandardLithMaterial(Texture2D albedo, Texture2D normal, Color tint, float smoothness, float metallic, Vector2 tiling, float emissionIntensity = 0f, Color? emissionCol = null)
        {
            var m = ProceduralTextures.MakeLitMaterial(tint, smoothness, metallic, albedo, normal, tiling);
            if (emissionCol.HasValue && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emissionCol.Value * emissionIntensity);
            }
            return m;
        }
    }
}
