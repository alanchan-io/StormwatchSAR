using Stormwatch.Core;
using UnityEngine;

namespace Stormwatch.Graphics
{
    public struct PBRTextureSet
    {
        public Texture2D Albedo;
        public Texture2D Normal;
        public Texture2D ARM;
        public Texture2D Roughness;
    }

    /// <summary>
    /// Procedural high-resolution PBR Texture2D & tangent-space NormalMap synthesizer.
    /// Produces crisp weathered basalt rock, striped lighthouse masonry, riveted rescue orange hull steel,
    /// non-slip diamond-plate deck, damp harbor concrete, rusted freighter steel, timber planks,
    /// SAR 104 cabin decal, soft particle sprite, and wake foam ribbon.
    /// </summary>
    public static class ProceduralTextures
    {
        public static PBRTextureSet Basalt { get; private set; }
        public static PBRTextureSet Lighthouse { get; private set; }
        public static PBRTextureSet RescueHull { get; private set; }
        public static PBRTextureSet DeckPlate { get; private set; }
        public static PBRTextureSet Concrete { get; private set; }
        public static PBRTextureSet RustSteel { get; private set; }
        public static Texture2D ContainerNormal { get; private set; }
        public static Texture2D Wood { get; private set; }
        public static Texture2D SoftSprite { get; private set; }
        public static Texture2D RescueDecal { get; private set; }
        public static Texture2D WakeFoam { get; private set; }

        private static bool _generated;

        public static void EnsureGenerated()
        {
            if (_generated) return;
            Basalt = BuildBasalt();
            Lighthouse = BuildLighthouse();
            RescueHull = BuildRescueHull();
            DeckPlate = BuildDeckPlate();
            Concrete = BuildConcrete();
            RustSteel = BuildRustSteel();
            ContainerNormal = BuildContainerNormal();
            Wood = BuildWood();
            SoftSprite = BuildSoftSprite();
            RescueDecal = BuildRescueDecal();
            WakeFoam = BuildWakeFoam();
            _generated = true;
        }

        private static Texture2D HeightToNormal(float[] h, int w, int ht, float strength)
        {
            var tex = new Texture2D(w, ht, TextureFormat.RGBA32, true, true);
            tex.wrapMode = TextureWrapMode.Repeat;
            var cols = new Color32[w * ht];
            for (int y = 0; y < ht; y++)
            {
                int ym = (y - 1 + ht) % ht;
                int yp = (y + 1) % ht;
                for (int x = 0; x < w; x++)
                {
                    int xm = (x - 1 + w) % w;
                    int xp = (x + 1) % w;
                    float dx = (h[y * w + xp] - h[y * w + xm]) * strength;
                    float dy = (h[yp * w + x] - h[ym * w + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    cols[y * w + x] = new Color32(
                        (byte)Mathf.Clamp((n.x * 0.5f + 0.5f) * 255f, 0, 255),
                        (byte)Mathf.Clamp((n.y * 0.5f + 0.5f) * 255f, 0, 255),
                        (byte)Mathf.Clamp((n.z * 0.5f + 0.5f) * 255f, 0, 255),
                        255);
                }
            }
            tex.SetPixels32(cols);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D FinalizeAlbedo(Color32[] cols, int w, int ht, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            var tex = new Texture2D(w, ht, TextureFormat.RGBA32, true, false);
            tex.wrapMode = wrap;
            tex.anisoLevel = 8;
            tex.SetPixels32(cols);
            tex.Apply(true, false);
            return tex;
        }

        private static PBRTextureSet BuildBasalt()
        {
            const int S = 512;
            var cols = new Color32[S * S];
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
            {
                float v = y / (float)S;
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float px = Mathf.Sin(u * 6.2831853f) * 1.6f + 5f;
                    float py = Mathf.Cos(u * 6.2831853f) * 1.6f + 5f;
                    float strata = NoiseMath.Fbm2(u * 4.5f + NoiseMath.Fbm2(px, v * 5.5f, 3) * 0.72f, v * 16f, 4);
                    float colJoint = NoiseMath.RidgedFbm2(u * 14f, v * 3.5f, 3);
                    float grain = NoiseMath.Fbm2(u * 30f, v * 30f, 3);
                    float crack = Mathf.Abs(NoiseMath.Fbm2(px * 2.0f, py * 2.0f + v * 7f, 4) - 0.5f);
                    float fissure = crack < 0.055f ? (0.055f - crack) / 0.055f : 0f;
                    float lichen = Mathf.Clamp01((NoiseMath.Fbm2(u * 9f + 2f, v * 9f - 3f, 3) - 0.62f) * 3.2f) * (1f - fissure);

                    float lum = 0.22f + strata * 0.23f + colJoint * 0.14f + grain * 0.12f - fissure * 0.24f;
                    cols[y * S + x] = new Color32(
                        (byte)Mathf.Clamp(lum * 116f + lichen * 22f, 18, 178),
                        (byte)Mathf.Clamp(lum * 120f + lichen * 34f, 20, 182),
                        (byte)Mathf.Clamp(lum * 128f + lichen * 10f, 24, 190), 255);
                    h[y * S + x] = Mathf.Clamp01(strata * 0.45f + colJoint * 0.30f + grain * 0.25f - fissure * 0.55f);
                }
            }
            return new PBRTextureSet { Albedo = FinalizeAlbedo(cols, S, S), Normal = HeightToNormal(h, S, S, 6.8f) };
        }

        private static PBRTextureSet BuildLighthouse()
        {
            const int W = 512, H = 512;
            var cols = new Color32[W * H];
            var h = new float[W * H];
            var rng = new System.Random(91);
            float[] grime = new float[W];
            for (int x = 0; x < W; x++) grime[x] = (float)rng.NextDouble();

            for (int y = 0; y < H; y++)
            {
                float v = y / (float)H;
                int band = Mathf.FloorToInt(v * 5f);
                bool red = (band % 2) == 1;
                float rowPos = (v * 34f) % 1f;
                int rowIdx = Mathf.FloorToInt(v * 34f);

                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W;
                    float colPos = ((u * 8f) + (rowIdx % 2) * 0.5f) % 1f;
                    bool mortar = rowPos < 0.08f || colPos < 0.05f;
                    float grain = NoiseMath.Fbm2(u * 22f, v * 22f, 3);
                    float weather = NoiseMath.Fbm2(u * 10f, v * 3.5f, 3) * grime[x] * 0.24f;
                    float baseDark = (1f - NoiseMath.SmoothStep(0f, 0.30f, v)) * 0.28f;

                    float r = red ? 0.68f : 0.87f;
                    float g = red ? 0.17f : 0.85f;
                    float b = red ? 0.14f : 0.81f;
                    float shade = (mortar ? 0.72f : (0.94f + grain * 0.10f)) - weather - baseDark;

                    cols[y * W + x] = new Color32(
                        (byte)Mathf.Clamp(r * shade * 255f, 18, 250),
                        (byte)Mathf.Clamp(g * shade * 255f, 18, 250),
                        (byte)Mathf.Clamp(b * shade * 255f, 18, 250), 255);
                    h[y * W + x] = mortar ? 0.15f : 0.75f + grain * 0.25f;
                }
            }
            return new PBRTextureSet { Albedo = FinalizeAlbedo(cols, W, H), Normal = HeightToNormal(h, W, H, 4.2f) };
        }

        private static PBRTextureSet BuildRescueHull()
        {
            const int S = 512;
            var cols = new Color32[S * S];
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
            {
                float v = y / (float)S; // 0 = bottom, 1 = top
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float salt = NoiseMath.Fbm2(u * 16f, v * 4f, 3);
                    float micro = NoiseMath.Fbm2(u * 40f, v * 40f, 2);

                    Color c;
                    if (v < 0.24f) c = new Color(0.09f, 0.13f, 0.17f);       // dark navy antifouling hull bottom
                    else if (v < 0.29f) c = new Color(0.92f, 0.94f, 0.95f);  // crisp waterline boot stripe
                    else c = new Color(0.87f, 0.29f, 0.08f);                 // international rescue orange

                    // Salt streak haze near spray line
                    float streak = Mathf.Clamp01((salt - 0.56f) * 2.2f) * (v > 0.29f ? 0.18f : 0.06f);
                    c = Color.Lerp(c, new Color(0.88f, 0.92f, 0.95f), streak);

                    // Welded plate seams & rivets
                    float seamY = Mathf.Abs(((v * 6f) % 1f) - 0.5f);
                    float seam = seamY > 0.475f ? -0.18f : 0f;
                    float rivet = (seamY > 0.43f && seamY < 0.46f && ((u * 26f) % 1f) < 0.22f) ? 0.25f : 0f;
                    float factor = 0.94f + micro * 0.08f + seam * 0.4f;

                    cols[y * S + x] = new Color32(
                        (byte)Mathf.Clamp(c.r * factor * 255f, 0, 255),
                        (byte)Mathf.Clamp(c.g * factor * 255f, 0, 255),
                        (byte)Mathf.Clamp(c.b * factor * 255f, 0, 255), 255);
                    h[y * S + x] = Mathf.Clamp01(0.55f + seam + rivet + micro * 0.08f);
                }
            }
            return new PBRTextureSet { Albedo = FinalizeAlbedo(cols, S, S), Normal = HeightToNormal(h, S, S, 3.6f) };
        }

        private static PBRTextureSet BuildDeckPlate()
        {
            const int S = 256;
            var cols = new Color32[S * S];
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    int gx = x % 16;
                    int gy = y % 16;
                    bool alt = ((x / 16) + (y / 16)) % 2 == 0;
                    float rx = gx - 8f;
                    float ry = gy - 8f;
                    float d = alt ? Mathf.Abs(rx - ry) * 0.7f : Mathf.Abs(rx + ry) * 0.7f;
                    float len = alt ? Mathf.Abs(rx + ry) * 0.7f : Mathf.Abs(rx - ry) * 0.7f;
                    bool stud = d < 1.35f && len < 4.5f;
                    float grit = NoiseMath.ValueNoise2(x * 0.25f, y * 0.25f);
                    float lum = stud ? 0.31f : (0.19f + grit * 0.05f);
                    cols[y * S + x] = new Color32(
                        (byte)(lum * 225),
                        (byte)(lum * 245),
                        (byte)(lum * 265), 255);
                    h[y * S + x] = stud ? 0.88f : 0.25f + grit * 0.1f;
                }
            }
            return new PBRTextureSet { Albedo = FinalizeAlbedo(cols, S, S), Normal = HeightToNormal(h, S, S, 4.5f) };
        }

        private static PBRTextureSet BuildConcrete()
        {
            const int S = 512;
            var cols = new Color32[S * S];
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float n = NoiseMath.Fbm2(x / 64f, y / 64f, 4);
                    float fine = NoiseMath.Fbm2(x / 10f, y / 10f, 2);
                    bool joint = (x % 128 < 3) || (y % 128 < 3);
                    float v = Mathf.Clamp(0.40f + n * 0.24f + fine * 0.08f - (joint ? 0.18f : 0f), 0.18f, 0.76f);
                    cols[y * S + x] = new Color32((byte)(v * 245), (byte)(v * 250), (byte)(v * 255), 255);
                    h[y * S + x] = joint ? 0.1f : n * 0.65f + fine * 0.35f;
                }
            }
            return new PBRTextureSet { Albedo = FinalizeAlbedo(cols, S, S), Normal = HeightToNormal(h, S, S, 3.8f) };
        }

        private static PBRTextureSet BuildRustSteel()
        {
            const int S = 512;
            var cols = new Color32[S * S];
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
            {
                float v = y / (float)S;
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S;
                    float streak = NoiseMath.Fbm2(u * 26f, v * 3.5f, 4);
                    float patch = NoiseMath.Fbm2(u * 9f, v * 9f, 3);
                    Color steel = v < 0.38f ? new Color(0.36f, 0.14f, 0.11f) : new Color(0.15f, 0.19f, 0.23f);
                    float rustAmt = Mathf.Clamp01((streak - 0.44f) * 2.5f) * Mathf.Clamp01(patch * 1.4f);
                    Color rust = new Color(0.48f, 0.22f, 0.10f);
                    Color c = Color.Lerp(steel, rust, rustAmt * 0.85f);
                    cols[y * S + x] = new Color32(
                        (byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), 255);
                    h[y * S + x] = 0.5f + rustAmt * 0.35f + patch * 0.15f;
                }
            }
            return new PBRTextureSet { Albedo = FinalizeAlbedo(cols, S, S), Normal = HeightToNormal(h, S, S, 3.5f) };
        }

        private static Texture2D BuildContainerNormal()
        {
            const int S = 256;
            var h = new float[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float wave = Mathf.Sin(x / (float)S * 6.2831853f * 18f) * 0.35f + 0.5f;
                    bool frame = x < 8 || x > S - 8 || y < 10 || y > S - 10;
                    h[y * S + x] = frame ? 0.92f : wave;
                }
            return HeightToNormal(h, S, S, 5.2f);
        }

        private static Texture2D BuildWood()
        {
            const int S = 256;
            var cols = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    int plank = x / 32;
                    bool gap = (x % 32) < 2;
                    float grain = NoiseMath.Fbm2(x * 0.45f, y * 0.04f, 3);
                    float shade = gap ? 0.42f : (0.78f + NoiseMath.Hash2(plank, 3) * 0.24f) * (0.85f + grain * 0.25f);
                    cols[y * S + x] = new Color32(
                        (byte)Mathf.Clamp(98 * shade, 15, 210),
                        (byte)Mathf.Clamp(82 * shade, 14, 195),
                        (byte)Mathf.Clamp(66 * shade, 12, 180), 255);
                }
            }
            return FinalizeAlbedo(cols, S, S);
        }

        private static Texture2D BuildSoftSprite()
        {
            const int S = 128;
            var cols = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                float dy = (y / (float)(S - 1)) * 2f - 1f;
                for (int x = 0; x < S; x++)
                {
                    float dx = (x / (float)(S - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = Mathf.Clamp01(1f - r);
                    float wisp = 0.78f + 0.28f * NoiseMath.Fbm2((dx + 1f) * 2.5f, (dy + 1f) * 2.5f, 3);
                    float a = Mathf.Clamp01(edge * edge * (3f - 2f * edge) * wisp);
                    cols[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            return FinalizeAlbedo(cols, S, S, TextureWrapMode.Clamp);
        }

        private static Texture2D BuildRescueDecal()
        {
            const int W = 512, H = 128;
            var cols = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    if (y < 20 || y > 108 || x < 16 || x > 496)
                    {
                        cols[y * W + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    if (x < 140) cols[y * W + x] = new Color32(22, 54, 88, 255);      // Coast Guard Navy block
                    else if (x < 162) cols[y * W + x] = new Color32(255, 102, 34, 255); // Diagonal/rescue stripe
                    else cols[y * W + x] = new Color32(242, 246, 250, 255);             // Crisp white plate
                }
            }
            return FinalizeAlbedo(cols, W, H, TextureWrapMode.Clamp);
        }

        private static Texture2D BuildWakeFoam()
        {
            const int W = 128, H = 256;
            var cols = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)(H - 1);
                float fadeY = Mathf.Sin(v * Mathf.PI);
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)(W - 1);
                    float c = Mathf.Abs(u - 0.5f) * 2f;
                    float edge = Mathf.Exp(-Mathf.Pow((c - 0.56f) / 0.24f, 2f));
                    float fill = Mathf.Exp(-Mathf.Pow(c / 0.45f, 2f)) * 0.5f;
                    float n = NoiseMath.Fbm2(u * 9f, v * 12f, 3);
                    float a = Mathf.Clamp01((edge * 0.85f + fill) * fadeY * (0.55f + n * 0.72f));
                    cols[y * W + x] = new Color32(242, 249, 255, (byte)(a * 255f));
                }
            }
            return FinalizeAlbedo(cols, W, H, TextureWrapMode.Clamp);
        }

        public static Material MakeLitMaterial(Color baseColor, float smoothness = 0.45f, float metallic = 0.05f, Texture2D albedo = null, Texture2D normal = null, Vector2? tiling = null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            var m = new Material(s);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (albedo != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", albedo);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", albedo);
            }
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1.0f);
            }
            if (tiling.HasValue)
            {
                if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", tiling.Value);
                if (m.HasProperty("_MainTex")) m.SetTextureScale("_MainTex", tiling.Value);
            }
            return m;
        }

        public static Material MakeTransparentLit(Color baseColor, float smoothness = 0.92f)
        {
            var m = MakeLitMaterial(baseColor, smoothness, 0.12f);
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            return m;
        }

        public static Material MakeEmissive(Color color, float intensity = 3.0f)
        {
            var m = MakeLitMaterial(color, 0.25f, 0f);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * intensity);
            }
            return m;
        }
    }
}
