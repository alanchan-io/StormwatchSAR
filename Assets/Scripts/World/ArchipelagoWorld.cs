using System.Collections.Generic;
using Stormwatch.Core;
using Stormwatch.Graphics;
using UnityEngine;

namespace Stormwatch.World
{
    public class BuoyInstance
    {
        public Transform Root;
        public float X, Z;
        public bool Starboard;
        public Light BlinkLight;
        public Renderer LampRenderer;
        public Material LampMat;
        public float Phase;
    }

    public class BirdInstance
    {
        public Transform Root;
        public Transform WingL, WingR;
        public float Radius, Speed, Height, Angle, Phase;
        public Vector2 Center;
    }

    /// <summary>
    /// Single-source-of-truth archipelago terrain heightfield, baked depth map, Gerstner ocean meshes,
    /// concrete harbor pier, boathouse, crane, coastal spruce trees, striped lighthouse with rotating volumetric Fresnel beams,
    /// bobbing channel buoys, listing cargo freighter MV NORDHAVN, and circling seabirds.
    /// </summary>
    public class ArchipelagoWorld : MonoBehaviour
    {
        public Material OceanMat { get; private set; }
        public Material RockMat { get; private set; }
        public Texture2D DepthTex { get; private set; }
        public Transform LighthouseBeamPivot { get; private set; }
        public Light LighthouseSpot { get; private set; }
        public GameObject DropoffZoneVisual { get; private set; }
        public bool IsLargeMap { get; private set; }
        public static float CullScale = 1f;
        public static float FogScale = 1f;
        public bool IsBuilt { get; private set; }

        // ----- Active map profile (small mission archipelago vs large open exploration chart) -----
        public static float WorldHalf { get; private set; } = GameConstants.WorldHalf;
        public static int ActiveDepthRes { get; private set; } = GameConstants.DepthTexSize;
        public static float ActiveOceanInner { get; private set; } = GameConstants.OceanInnerSize;
        public static float ActiveOceanOuter { get; private set; } = GameConstants.OceanOuterHalf;
        public static Vector2 ActiveLighthousePos { get; private set; } = GameConstants.LighthousePos;
        public static Vector2 ActivePierOrigin { get; private set; } = GameConstants.PierOrigin;
        public static Vector2 ActiveDropoffPos { get; private set; } = GameConstants.DropoffPos;
        public static Vector2 ActiveFreighterPos { get; private set; } = GameConstants.FreighterPos;
        public static Vector2 ActiveSpawnPos { get; private set; } = GameConstants.SpawnPos;
        public static float ActiveSpawnYawDeg { get; private set; } = GameConstants.SpawnYawDeg;

        private readonly List<BuoyInstance> _buoys = new List<BuoyInstance>();
        private readonly List<BirdInstance> _birds = new List<BirdInstance>();
        private readonly List<Material> _beamMats = new List<Material>();
        private readonly List<Light> _harborLights = new List<Light>();
        private readonly List<Light> _freighterLights = new List<Light>();
        private readonly List<CullChunk> _cullChunks = new List<CullChunk>();
        private Transform _freighterRoot;
        private Material _dropoffMat;
        private Plane[] _frustumPlanes = new Plane[6];
        private Camera _cullCam;

        private class CullChunk
        {
            public GameObject Go;
            public Renderer R;
            public Bounds Bounds;
            public float MaxDist;
            public bool CastShadow;
        }

        public struct Landmass
        {
            public float X, Z, Rx, Rz, Peak, Crag;
            public int Biome; // 0 = dense forest, 1 = mixed coastal, 2 = arid desert island
            public Landmass(float x, float z, float rx, float rz, float peak, float crag, int biome = 0)
            {
                X = x; Z = z; Rx = rx; Rz = rz; Peak = peak; Crag = crag; Biome = biome;
            }
        }

        private static readonly Landmass[] SmallIslands = new Landmass[]
        {
            // Main Lighthouse Island (sculpted plateau + cove)
            new Landmass(-118f, -94f, 82f, 76f, 38f, 0.42f),
            new Landmass(-80f, -138f, 44f, 38f, 22f, 0.55f),
            new Landmass(-164f, -126f, 40f, 36f, 24f, 0.62f),
            new Landmass(-58f, -44f, 30f, 24f, 11f, 0.35f),
            // North Basalt Stacks
            new Landmass(112f, -168f, 38f, 32f, 29f, 0.72f),
            new Landmass(64f, -196f, 22f, 19f, 16f, 0.78f),
            new Landmass(158f, -194f, 19f, 22f, 14f, 0.75f),
            // East Granite Headland
            new Landmass(204f, 68f, 48f, 42f, 27f, 0.62f),
            new Landmass(238f, 30f, 28f, 26f, 13f, 0.58f),
            // South Reef Cluster (low dark rocks with heavy surf)
            new Landmass(-74f, 186f, 24f, 18f, 6.2f, 0.85f),
            new Landmass(-114f, 174f, 16f, 14f, 4.5f, 0.90f),
            new Landmass(-42f, 206f, 13f, 12f, 2.4f, 0.85f),
            // West Skerry
            new Landmass(-226f, 56f, 34f, 30f, 23f, 0.70f),
        };

        // Large open-world chart: ~1.5 km x 1.5 km with ~30 islands, fjords, stacks, reefs & remote bays
        private static Landmass[] _largeIslandsCache;
        private static Landmass[] GetLargeIslands()
        {
            if (_largeIslandsCache != null) return _largeIslandsCache;
            var list = new List<Landmass>();
            // Hand-placed anchor islands near harbor & lighthouse (NW)
            (float x, float z, float rx, float rz, float pk, float cr, int biome)[] anchors =
            {
                (-620f, -540f, 196f, 184f, 68f, 0.46f, 0),
                (-432f, -762f, 108f, 96f, 46f, 0.58f, 0),
                (-834f, -704f, 102f, 94f, 50f, 0.64f, 1),
                (-270f, -30f, 70f, 60f, 21f, 0.38f, 2),
                (-932f, -352f, 86f, 76f, 33f, 0.56f, 1),
            };
            foreach (var a in anchors) list.Add(new Landmass(a.x, a.z, a.rx, a.rz, a.pk, a.cr, a.cr > 1f ? 0 : a.biome));
            // Generated archipelago across the 7.2 km chart (11 x 11 stratified cells + satellite islets)
            var rng = new System.Random(90210);
            float[] cell = { -2950f, -2360f, -1770f, -1180f, -590f, 0f, 590f, 1180f, 1770f, 2360f, 2950f };
            foreach (float gx in cell)
            {
                foreach (float gz in cell)
                {
                    if (rng.NextDouble() < 0.24) continue; // open deep-water passages
                    float x = gx + ((float)rng.NextDouble() - 0.5f) * 390f;
                    float z = gz + ((float)rng.NextDouble() - 0.5f) * 390f;
                    // keep harbor / spawn basin clear
                    if (Vector2.Distance(new Vector2(x, z), new Vector2(-350f, -300f)) < 330f) continue;
                    float rBase = 58f + (float)rng.NextDouble() * 118f;
                    float peak = 12f + (float)rng.NextDouble() * 46f + rBase * 0.17f;
                    float crag = 0.42f + (float)rng.NextDouble() * 0.42f;
                    double br = rng.NextDouble();
                    int biome = br < 0.66 ? 0 : (br < 0.90 ? 1 : 2);
                    list.Add(new Landmass(x, z, rBase * (0.8f + (float)rng.NextDouble() * 0.5f), rBase * (0.8f + (float)rng.NextDouble() * 0.5f), peak, crag, biome));
                    if (rng.NextDouble() < 0.5)
                    {
                        float a = (float)rng.NextDouble() * 6.28f;
                        float d = rBase * (1.32f + (float)rng.NextDouble() * 0.48f);
                        list.Add(new Landmass(x + Mathf.Cos(a) * d, z + Mathf.Sin(a) * d, 22f + (float)rng.NextDouble() * 34f, 22f + (float)rng.NextDouble() * 34f, 7f + (float)rng.NextDouble() * 15f, 0.78f));
                    }
                }
            }
            _largeIslandsCache = list.ToArray();
            return _largeIslandsCache;
        }

        private static readonly Landmass[] LargeIslands = new Landmass[]
        {
            // Main lighthouse massif (NW)
            new Landmass(-236f, -214f, 118f, 110f, 52f, 0.46f),
            new Landmass(-164f, -316f, 66f, 58f, 34f, 0.58f),
            new Landmass(-330f, -296f, 62f, 56f, 38f, 0.64f),
            new Landmass(-140f, -108f, 50f, 42f, 17f, 0.38f),
            new Landmass(-380f, -120f, 54f, 44f, 26f, 0.56f),
            // North basalt stacks & fjord cliffs
            new Landmass(46f, -372f, 64f, 52f, 42f, 0.70f),
            new Landmass(150f, -432f, 42f, 36f, 26f, 0.76f),
            new Landmass(-58f, -470f, 36f, 44f, 30f, 0.70f),
            new Landmass(250f, -330f, 48f, 42f, 24f, 0.66f),
            // East granite headlands & lighthouses
            new Landmass(430f, 110f, 88f, 74f, 44f, 0.62f),
            new Landmass(512f, 48f, 48f, 44f, 23f, 0.58f),
            new Landmass(520f, 286f, 42f, 36f, 20f, 0.68f),
            new Landmass(352f, -132f, 46f, 40f, 22f, 0.64f),
            // South reefs & low skerries with heavy surf
            new Landmass(-168f, 424f, 48f, 36f, 12f, 0.85f),
            new Landmass(-248f, 386f, 30f, 26f, 9f, 0.90f),
            new Landmass(-88f, 466f, 26f, 24f, 6.2f, 0.86f),
            new Landmass(70f, 390f, 42f, 34f, 15f, 0.78f),
            new Landmass(190f, 486f, 30f, 26f, 9f, 0.84f),
            // West skerries
            new Landmass(-506f, 92f, 60f, 54f, 38f, 0.70f),
            new Landmass(-566f, -42f, 40f, 36f, 22f, 0.68f),
            new Landmass(-430f, 282f, 52f, 46f, 28f, 0.60f),
            // Central island chain (sheltered sounds between them)
            new Landmass(64f, -86f, 46f, 38f, 25f, 0.55f),
            new Landmass(214f, 28f, 52f, 42f, 28f, 0.50f),
            new Landmass(148f, 262f, 60f, 48f, 30f, 0.60f),
            new Landmass(-40f, 186f, 38f, 32f, 16f, 0.50f),
            new Landmass(390f, 330f, 54f, 44f, 26f, 0.66f),
            new Landmass(-20f, -252f, 42f, 36f, 18f, 0.55f),
            new Landmass(272f, -286f, 48f, 40f, 22f, 0.60f),
            new Landmass(-304f, 156f, 34f, 30f, 12f, 0.66f),
        };

        private static readonly BuoyDef[] LargeBuoys = new BuoyDef[]
        {
            new BuoyDef { X = -60f, Z = 80f, Starboard = true },
            new BuoyDef { X = 60f, Z = 140f, Starboard = false },
            new BuoyDef { X = 160f, Z = -140f, Starboard = true },
            new BuoyDef { X = -40f, Z = -100f, Starboard = false },
            new BuoyDef { X = -120f, Z = 40f, Starboard = true },
            new BuoyDef { X = 110f, Z = -350f, Starboard = false },
            new BuoyDef { X = 250f, Z = -215f, Starboard = true },
            new BuoyDef { X = 360f, Z = 60f, Starboard = false },
            new BuoyDef { X = 420f, Z = 195f, Starboard = true },
            new BuoyDef { X = 250f, Z = 150f, Starboard = false },
            new BuoyDef { X = 90f, Z = 315f, Starboard = true },
            new BuoyDef { X = -80f, Z = 330f, Starboard = false },
            new BuoyDef { X = -260f, Z = 250f, Starboard = true },
            new BuoyDef { X = -430f, Z = 185f, Starboard = false },
            new BuoyDef { X = -520f, Z = 20f, Starboard = true },
            new BuoyDef { X = -485f, Z = -205f, Starboard = false },
            new BuoyDef { X = -345f, Z = -55f, Starboard = true },
            new BuoyDef { X = -90f, Z = -405f, Starboard = false },
            new BuoyDef { X = 80f, Z = -205f, Starboard = true },
            new BuoyDef { X = 320f, Z = 420f, Starboard = false },
            new BuoyDef { X = -900f, Z = -950f, Starboard = true },
            new BuoyDef { X = -1600f, Z = -1300f, Starboard = false },
            new BuoyDef { X = 1500f, Z = -1500f, Starboard = true },
            new BuoyDef { X = 2400f, Z = -800f, Starboard = false },
            new BuoyDef { X = 2800f, Z = 900f, Starboard = true },
            new BuoyDef { X = 1700f, Z = 2300f, Starboard = false },
            new BuoyDef { X = -400f, Z = 2600f, Starboard = true },
            new BuoyDef { X = -1900f, Z = 1900f, Starboard = false },
            new BuoyDef { X = -2700f, Z = 400f, Starboard = true },
            new BuoyDef { X = -2200f, Z = -1800f, Starboard = false },
        };

        private static Landmass[] _activeIslands = SmallIslands;
        private static Landmass[] LargeIslandsCacheRef => _largeIslandsCache;

        public static void ConfigureProfile(bool largeMap)
        {
            if (largeMap)
            {
                WorldHalf = GameConstants.LargeWorldHalf;
                ActiveDepthRes = GameConstants.LargeDepthTexSize;
                ActiveOceanInner = GameConstants.LargeOceanInnerSize;
                ActiveOceanOuter = GameConstants.LargeOceanOuterHalf;
                ActiveLighthousePos = GameConstants.LargeLighthousePos;
                ActivePierOrigin = GameConstants.LargePierOrigin;
                ActiveDropoffPos = GameConstants.LargeDropoffPos;
                ActiveFreighterPos = GameConstants.LargeFreighterPos;
                ActiveSpawnPos = GameConstants.LargeSpawnPos;
                ActiveSpawnYawDeg = GameConstants.LargeSpawnYawDeg;
                _activeIslands = GetLargeIslands();
                FogScale = 0.28f;
            }
            else
            {
                WorldHalf = GameConstants.WorldHalf;
                ActiveDepthRes = GameConstants.DepthTexSize;
                ActiveOceanInner = GameConstants.OceanInnerSize;
                ActiveOceanOuter = GameConstants.OceanOuterHalf;
                ActiveLighthousePos = GameConstants.LighthousePos;
                ActivePierOrigin = GameConstants.PierOrigin;
                ActiveDropoffPos = GameConstants.DropoffPos;
                ActiveFreighterPos = GameConstants.FreighterPos;
                ActiveSpawnPos = GameConstants.SpawnPos;
                ActiveSpawnYawDeg = GameConstants.SpawnYawDeg;
                _activeIslands = SmallIslands;
                FogScale = 1.0f;
            }
        }

        public static int GetLargeIslandCount() { return GetLargeIslands().Length; }

        /// <summary>Returns the dominant island biome at world XZ (0 forest, 1 mixed, 2 arid, -1 open sea).</summary>
        public static int GetBiomeAt(float x, float z)
        {
            float best = 0f; int biome = -1;
            for (int i = 0; i < _activeIslands.Length; i++)
            {
                Landmass m = _activeIslands[i];
                float dx = (x - m.X) / m.Rx, dz = (z - m.Z) / m.Rz;
                float d2 = dx * dx + dz * dz;
                if (d2 > 2.4f) continue;
                float w = (3f - d2) * m.Peak;
                if (w > best) { best = w; biome = m.Biome; }
            }
            return biome;
        }

        public static float GetTerrainHeight(float x, float z)
        {
            float h = -24f;
            float n = NoiseMath.Fbm2(x * 0.019f + 12f, z * 0.019f + 7f, 4);
            float ridge = NoiseMath.RidgedFbm2(x * 0.036f + 4f, z * 0.036f + 19f, 4);
            float detail = NoiseMath.RidgedFbm2(x * 0.095f - 8f, z * 0.095f + 3f, 3);

            for (int i = 0; i < _activeIslands.Length; i++)
            {
                Landmass m = _activeIslands[i];
                float dx = (x - m.X) / m.Rx;
                float dz = (z - m.Z) / m.Rz;
                float d2 = dx * dx + dz * dz;
                if (d2 > 2.9f) continue;

                float falloff = Mathf.Exp(-Mathf.Pow(d2, 1.18f) * 1.42f);
                float profile = m.Peak * falloff * (0.64f + n * 0.30f + ridge * m.Crag * 0.58f + detail * 0.14f) - 4.8f;
                if (profile > 2.5f)
                    profile += Mathf.Sin(profile * 0.58f) * 0.55f * m.Crag;
                if (profile > h) h = Mathf.Lerp(h, profile, 0.96f);
            }

            // Carve flat lighthouse pad on Main Island
            float dlx = x - ActiveLighthousePos.x;
            float dlz = z - ActiveLighthousePos.y;
            float dl = Mathf.Sqrt(dlx * dlx + dlz * dlz);
            if (dl < 22f)
            {
                float blend = 1f - NoiseMath.SmoothStep(8f, 22f, dl);
                h = Mathf.Lerp(h, 20.5f, blend);
            }

            // Grounded solid stone abutment right at pier root
            float dpx = x - ActivePierOrigin.x;
            float dpz = z - ActivePierOrigin.y;
            float dp = Mathf.Sqrt(dpx * dpx + dpz * dpz);
            if (dp < 14f) h = Mathf.Lerp(h, Mathf.Max(h, 2.2f), 1f - NoiseMath.SmoothStep(5f, 14f, dp));

            // Carve sheltered deep harbor basin SE of pier
            float dhx = x - ActiveDropoffPos.x;
            float dhz = z - ActiveDropoffPos.y;
            float dh = Mathf.Sqrt(dhx * dhx + dhz * dhz);
            float basinR = _activeIslands == LargeIslands || (LargeIslandsCacheRef != null && ReferenceEquals(_activeIslands, LargeIslandsCacheRef)) ? 52f : 34f;
            if (dh < basinR)
            {
                float b = 1f - NoiseMath.SmoothStep(basinR * 0.52f, basinR, dh);
                h = Mathf.Lerp(h, Mathf.Min(h, -11.5f), b);
            }

            return h;
        }

        public static float GetWaterDepth(float x, float z)
        {
            return Mathf.Max(0f, -GetTerrainHeight(x, z));
        }

        /// <summary>Switches map profile at runtime (large exploration chart vs small mission archipelago) and rebuilds everything.</summary>
        public void SetMapMode(bool largeMap)
        {
            IsLargeMap = largeMap;
            ConfigureProfile(largeMap);
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);
            _buoys.Clear();
            _birds.Clear();
            _beamMats.Clear();
            _harborLights.Clear();
            _freighterLights.Clear();
            _cullChunks.Clear();
            BuildWorld(largeMap);
        }

        public void BuildWorld(bool largeMap = false)
        {
            IsLargeMap = largeMap;
            ConfigureProfile(largeMap);
            ProceduralTextures.EnsureGenerated();
            _cullCam = Camera.main;

            BakeDepthTexture();
            BuildOcean();
            BuildIslandMesh();
            BuildCoastalBoulders();
            BuildHarbor();
            BuildCoastalTrees();
            BuildUndergrowth();
            BuildLighthouse();
            BuildChannelBuoys();
            BuildFreighter();
            BuildDropoffRing();
            BuildSeabirds();
            IsBuilt = true;
        }

        private void BakeDepthTexture()
        {
            int s = ActiveDepthRes;
            DepthTex = new Texture2D(s, s, TextureFormat.RFloat, false, true);
            DepthTex.wrapMode = TextureWrapMode.Clamp;
            DepthTex.filterMode = FilterMode.Bilinear;
            var cols = new Color[s * s];
            float half = WorldHalf;

            for (int y = 0; y < s; y++)
            {
                float wz = Mathf.Lerp(-half, half, y / (float)(s - 1));
                for (int x = 0; x < s; x++)
                {
                    float wx = Mathf.Lerp(-half, half, x / (float)(s - 1));
                    float depth = Mathf.Clamp01(Mathf.Max(0f, -GetTerrainHeight(wx, wz)) / 42f);
                    cols[y * s + x] = new Color(depth, depth, depth, 1f);
                }
            }
            DepthTex.SetPixels(cols);
            DepthTex.Apply(false, false);
        }

        private void BuildOcean()
        {
            Shader s = Shader.Find("Stormwatch/GerstnerWaveOcean");
            OceanMat = new Material(s != null ? s : Shader.Find("Universal Render Pipeline/Lit"));
            OceanMat.SetTexture("_DepthTex", DepthTex);
            OceanMat.SetFloat("_WorldHalf", WorldHalf);
            // Real seamless FFT ripple normals + ambientCG foam texture + lacy foam breakup mask
            var waterNormalA = TextureBank.LoadTex("Textures/water/ocean_normal_a");
            var waterNormalB = TextureBank.LoadTex("Textures/water/ocean_normal_b");
            var foamTex = TextureBank.LoadTex("Textures/foam/height");
            var foamMask = TextureBank.LoadTex("Textures/water/foam_mask");
            if (waterNormalA != null) OceanMat.SetTexture("_WaterNormalA", waterNormalA);
            if (waterNormalB != null) OceanMat.SetTexture("_WaterNormalB", waterNormalB);
            if (foamTex != null) OceanMat.SetTexture("_FoamTex", foamTex);
            if (foamMask != null) OceanMat.SetTexture("_FoamMask", foamMask);
            OceanMat.SetFloat("_PlanarEnabled", 0f);

            // High-density static inner mesh (adaptive resolution for big chart)
            GameObject innerGo = new GameObject("OceanInner");
            innerGo.layer = 4; // Water layer: excluded from planar reflection camera
            innerGo.transform.SetParent(transform, false);
            var mf = innerGo.AddComponent<MeshFilter>();
            mf.sharedMesh = CreateGridMesh(ActiveOceanInner, IsLargeMap ? 230 : 190);
            var mr = innerGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = OceanMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            // Far horizon skirt
            GameObject skirtGo = new GameObject("OceanSkirt");
            skirtGo.layer = 4;
            skirtGo.transform.SetParent(transform, false);
            var smf = skirtGo.AddComponent<MeshFilter>();
            smf.sharedMesh = CreateSkirtMesh(ActiveOceanInner * 0.495f, ActiveOceanOuter);
            var smr = skirtGo.AddComponent<MeshRenderer>();
            smr.sharedMaterial = OceanMat;
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smr.receiveShadows = false;
        }

        private Mesh CreateGridMesh(float size, int res)
        {
            int vertCount = (res + 1) * (res + 1);
            var verts = new Vector3[vertCount];
            var indices = new int[res * res * 6];
            float half = size * 0.5f;
            float step = size / res;

            for (int z = 0; z <= res; z++)
            {
                for (int x = 0; x <= res; x++)
                {
                    verts[z * (res + 1) + x] = new Vector3(-half + x * step, 0f, -half + z * step);
                }
            }

            int idx = 0;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    int i0 = z * (res + 1) + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + (res + 1);
                    int i3 = i2 + 1;
                    indices[idx++] = i0; indices[idx++] = i2; indices[idx++] = i1;
                    indices[idx++] = i1; indices[idx++] = i2; indices[idx++] = i3;
                }
            }

            var mesh = new Mesh();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size + 20f, 30f, size + 20f));
            return mesh;
        }

        private Mesh CreateSkirtMesh(float innerHalf, float outerHalf)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float y = -0.05f;
            void AddQuad(float x0, float z0, float x1, float z1)
            {
                int b = verts.Count;
                verts.Add(new Vector3(x0, y, z0));
                verts.Add(new Vector3(x1, y, z0));
                verts.Add(new Vector3(x1, y, z1));
                verts.Add(new Vector3(x0, y, z1));
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }
            AddQuad(-outerHalf, innerHalf, outerHalf, outerHalf);
            AddQuad(-outerHalf, -outerHalf, outerHalf, -innerHalf);
            AddQuad(-outerHalf, -innerHalf, -innerHalf, innerHalf);
            AddQuad(innerHalf, -innerHalf, outerHalf, innerHalf);

            var mesh = new Mesh();
            mesh.vertices = verts.ToArray();
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(outerHalf * 2f, 20f, outerHalf * 2f));
            return mesh;
        }

        private void BuildIslandMesh()
        {
            // Photoreal world triplanar cliffs: lush forest/mixed islands use grass+moss tops; arid islands use warm sand tops
            RockMat = TextureBank.MakeIslandMaterial();
            Material aridMat = TextureBank.MakeIslandMaterial("island_sand_triplanar", "sand", new Color(1.30f, 1.16f, 0.95f, 1f), 0.30f, 0.7f, 3.4f);

            int RES = IsLargeMap ? 230 : 180;
            float size = WorldHalf * 2f;
            float half = WorldHalf;
            float step = size / RES;
            var verts = new Vector3[(RES + 1) * (RES + 1)];
            for (int z = 0; z <= RES; z++)
            {
                float wz = -half + z * step;
                for (int x = 0; x <= RES; x++)
                {
                    float wx = -half + x * step;
                    verts[z * (RES + 1) + x] = new Vector3(wx, GetTerrainHeight(wx, wz), wz);
                }
            }

            var trisLush = new List<int>(RES * RES * 3);
            var trisArid = new List<int>(RES * RES * 3);
            for (int z = 0; z < RES; z++)
            {
                for (int x = 0; x < RES; x++)
                {
                    int i0 = z * (RES + 1) + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + (RES + 1);
                    int i3 = i2 + 1;
                    float maxY = Mathf.Max(Mathf.Max(verts[i0].y, verts[i1].y), Mathf.Max(verts[i2].y, verts[i3].y));
                    if (maxY < -14f) continue;
                    float cx = (verts[i0].x + verts[i3].x) * 0.5f;
                    float cz = (verts[i0].z + verts[i3].z) * 0.5f;
                    bool arid = IsLargeMap && GetBiomeAt(cx, cz) == 2;
                    var tl = arid ? trisArid : trisLush;
                    tl.Add(i0); tl.Add(i2); tl.Add(i1);
                    tl.Add(i1); tl.Add(i2); tl.Add(i3);
                }
            }

            void CreatePiece(string name, List<int> tris, Material mat)
            {
                if (tris.Count == 0) return;
                var mesh = new Mesh();
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.vertices = verts;
                mesh.triangles = tris.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var isl = new GameObject(name);
                isl.transform.SetParent(transform, false);
                isl.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = isl.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.receiveShadows = true;
                mr.castShadows = true;
                var col = isl.AddComponent<MeshCollider>();
                col.sharedMesh = mesh;
            }
            CreatePiece("ArchipelagoIslands", trisLush, RockMat);
            CreatePiece("ArchipelagoDesertIslands", trisArid, aridMat);
        }

        private void BuildCoastalBoulders()
        {
            var boulderMat = TextureBank.MakeTriplanarRock("boulder_shore_rock", "shore_rock", new Color(1.22f, 1.26f, 1.30f, 1f), 0.30f, 1.45f, 1.0f, 0.95f, 0.02f, 0f);
            Mesh rockA = ProceduralMeshes.CreateRockBoulderMesh(17);
            Mesh rockB = ProceduralMeshes.CreateRockBoulderMesh(43);
            var matsA = new List<Matrix4x4>();
            var matsB = new List<Matrix4x4>();
            var rng = new System.Random(2027);

            int targetBoulders = IsLargeMap ? 1100 : 280;
            float bLim = WorldHalf - 30f;
            for (int attempt = 0; attempt < (IsLargeMap ? 46000 : 4200) && matsA.Count + matsB.Count < targetBoulders; attempt++)
            {
                float x = (float)(rng.NextDouble() * bLim * 2f - bLim);
                float z = (float)(rng.NextDouble() * bLim * 2f - bLim);
                float h = GetTerrainHeight(x, z);
                if (h < -1.8f || h > 5.5f) continue;
                if (Vector2.Distance(new Vector2(x, z), ActiveDropoffPos) < 26f) continue;
                if (Vector2.Distance(new Vector2(x, z), ActivePierOrigin) < 14f) continue;

                bool seaStack = IsLargeMap && rng.NextDouble() < 0.14;
                float sx = seaStack ? 1.5f + (float)rng.NextDouble() * 1.6f : 1.6f + (float)rng.NextDouble() * 3.8f;
                float sy = seaStack ? 4.5f + (float)rng.NextDouble() * 5.5f : 1.2f + (float)rng.NextDouble() * 2.8f;
                float sz = seaStack ? 1.5f + (float)rng.NextDouble() * 1.6f : 1.6f + (float)rng.NextDouble() * 3.8f;
                float yaw = (float)(rng.NextDouble() * Mathf.PI * 2f);
                var m = Matrix4x4.TRS(new Vector3(x, h - 0.35f, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(sx, sy, sz));
                if ((matsA.Count + matsB.Count) % 2 == 0) matsA.Add(m); else matsB.Add(m);
            }

            if (matsA.Count > 0)
            {
                var go = new GameObject("CoastalBouldersA");
                go.transform.SetParent(transform, false);
                var meshA = ProceduralMeshes.CombineInstances(rockA, matsA);
                go.AddComponent<MeshFilter>().sharedMesh = meshA;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = boulderMat;
                mr.castShadows = true;
                mr.receiveShadows = true;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = meshA;
            }
            if (matsB.Count > 0)
            {
                var go = new GameObject("CoastalBouldersB");
                go.transform.SetParent(transform, false);
                var meshB = ProceduralMeshes.CombineInstances(rockB, matsB);
                go.AddComponent<MeshFilter>().sharedMesh = meshB;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = boulderMat;
                mr.castShadows = true;
                mr.receiveShadows = true;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = meshB;
            }
        }

        private void BuildHarbor()
        {
            GameObject harbor = new GameObject("RescueHarbor");
            harbor.transform.SetParent(transform, false);
            Vector2 orig = ActivePierOrigin;
            float angDeg = GameConstants.PierAngle * Mathf.Rad2Deg;
            harbor.transform.position = new Vector3(orig.x, 0f, orig.y);
            harbor.transform.rotation = Quaternion.Euler(0f, angDeg, 0f);

            // Uniform physical texel-density triplanar materials (real CC0 4K maps; ~0.5-1.5 m real-world tile sizes)
            var concreteMat = TextureBank.MakeTriplanarStatic("harbor_concrete", "concrete", new Color(1.16f, 1.16f, 1.13f, 1f), 0.60f, 1.25f, 0f, 0.85f, 0.02f, 1.0f, 0.22f, false);
            var woodMat = TextureBank.MakeTriplanarStatic("harbor_wood", "wood_planks", new Color(0.92f, 0.86f, 0.78f, 1f), 0.72f, 1.20f, 0f, 0.75f, 0.02f, 1.0f, 0.18f, false);
            var darkWoodMat = TextureBank.MakeTriplanarStatic("harbor_darkwood", "wood_planks", new Color(0.55f, 0.45f, 0.37f, 1f), 0.72f, 1.15f, 0f, 0.70f, 0.02f, 1.0f, 0.14f, false);
            var wallMat = TextureBank.MakeTriplanarStatic("harbor_wall", "wood_planks", new Color(1.28f, 1.20f, 1.05f, 1f), 0.75f, 1.10f, 0f, 0.78f, 0.02f, 1.0f, 0.18f, false);
            var steelMat = TextureBank.MakeTriplanarStatic("harbor_steel", "metal_plate", new Color(0.30f, 0.34f, 0.38f, 1f), 0.90f, 1.15f, 0.9f, 0.95f, 0.04f, 1.0f, 0.35f, true);
            var roofMat = TextureBank.MakeTriplanarStatic("harbor_roof", "metal_plate", new Color(0.18f, 0.24f, 0.30f, 1f), 0.85f, 1.25f, 0.7f, 0.88f, 0.03f, 1.0f, 0.32f, true);
            var winMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.78f, 0.42f), 2.2f);
            var lampMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.76f, 0.38f), 3.0f);
            var orangeMat = TextureBank.MakeTriplanarStatic("harbor_orange", "metal_plate", new Color(0.90f, 0.30f, 0.08f, 1f), 0.90f, 1.05f, 0.25f, 0.90f, 0.04f, 1.0f, 0.30f, true);
            var ropeMat = ProceduralTextures.MakeLitMaterial(new Color(0.76f, 0.65f, 0.46f), 0.92f, 0f);

            float len = GameConstants.PierLength;
            float wid = GameConstants.PierWidth;
            // Grounded concrete seawall abutment + main pier deck
            CreateBox("PierSeawall", harbor.transform, new Vector3(-1.0f, 0.10f, -2.2f), new Vector3(wid + 5.5f, 6.2f, 11f), concreteMat, true);
            CreateBox("PierDeck", harbor.transform, new Vector3(0f, 2.75f, len * 0.5f), new Vector3(wid, 1.15f, len), concreteMat, true);

            Mesh ropeCoil = ProceduralMeshes.CreateTorus(0.34f, 0.085f, 18, 8);
            // Wooden pilings + cross beams, bollards + coiled ropes + handrail stanchions
            for (float z = 4f; z <= len; z += 6.2f)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var pile = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pile.transform.SetParent(harbor.transform, false);
                    pile.transform.localPosition = new Vector3(side * (wid * 0.5f - 0.3f), -1.8f, z);
                    pile.transform.localScale = new Vector3(0.68f, 5.3f, 0.68f);
                    pile.GetComponent<Renderer>().sharedMaterial = woodMat;
                    Destroy(pile.GetComponent<Collider>());
                }
                CreateBox("PierCrossBeam", harbor.transform, new Vector3(0f, 2.0f, z), new Vector3(wid + 0.2f, 0.45f, 0.55f), darkWoodMat, false);
            }
            for (float z = 10f; z <= len - 2f; z += 6.0f)
            {
                var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.transform.SetParent(harbor.transform, false);
                post.transform.localPosition = new Vector3(-wid * 0.5f + 0.3f, 3.65f, z);
                post.transform.localScale = new Vector3(0.07f, 1.0f, 0.07f);
                post.GetComponent<Renderer>().sharedMaterial = steelMat;
                Destroy(post.GetComponent<Collider>());

                var bol = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bol.transform.SetParent(harbor.transform, false);
                bol.transform.localPosition = new Vector3(wid * 0.5f - 0.85f, 3.6f, z);
                bol.transform.localScale = new Vector3(0.36f, 0.65f, 0.36f);
                bol.GetComponent<Renderer>().sharedMaterial = steelMat;
                Destroy(bol.GetComponent<Collider>());

                var coil = new GameObject("HawserCoil");
                coil.transform.SetParent(harbor.transform, false);
                coil.transform.localPosition = new Vector3(wid * 0.5f - 0.85f, 3.40f, z);
                coil.transform.localScale = Vector3.one * 0.85f;
                coil.AddComponent<MeshFilter>().sharedMesh = ropeCoil;
                coil.AddComponent<MeshRenderer>().sharedMaterial = ropeMat;
            }
            CreateBox("PierHandrail", harbor.transform, new Vector3(-wid * 0.5f + 0.3f, 4.1f, len * 0.5f + 4f), new Vector3(0.08f, 0.08f, len - 12f), steelMat, false);

            // Stacked wooden cargo crates
            CreateBox("CargoCrate1", harbor.transform, new Vector3(-1.8f, 3.95f, 15.5f), new Vector3(1.6f, 1.3f, 2.1f), woodMat, false);
            var c2 = CreateBox("CargoCrate2", harbor.transform, new Vector3(-1.7f, 5.15f, 15.4f), new Vector3(1.3f, 1.1f, 1.4f), woodMat, false);
            c2.transform.localRotation = Quaternion.Euler(0f, 14f, 0f);

            // Gabled rescue boathouse with ridge cap, eaves, rescue door & warm windows
            CreateBox("Boathouse", harbor.transform, new Vector3(-2.6f, 5.4f, 4.5f), new Vector3(7.6f, 4.4f, 10.6f), wallMat, true);
            var roofL = CreateBox("BoathouseRoofL", harbor.transform, new Vector3(-4.7f, 8.2f, 4.5f), new Vector3(5.2f, 0.35f, 11.8f), roofMat, false);
            roofL.transform.localRotation = Quaternion.Euler(0f, 0f, -26.4f);
            var roofR = CreateBox("BoathouseRoofR", harbor.transform, new Vector3(-0.5f, 8.2f, 4.5f), new Vector3(5.2f, 0.35f, 11.8f), roofMat, false);
            roofR.transform.localRotation = Quaternion.Euler(0f, 0f, 26.4f);
            CreateBox("BoathouseRidge", harbor.transform, new Vector3(-2.6f, 9.35f, 4.5f), new Vector3(0.45f, 0.45f, 11.9f), steelMat, false);
            CreateBox("BoathouseDoor", harbor.transform, new Vector3(1.22f, 4.55f, 4.6f), new Vector3(0.2f, 2.5f, 1.9f), orangeMat, false);
            CreateBox("BoathouseDoorTrim", harbor.transform, new Vector3(1.20f, 4.55f, 4.6f), new Vector3(0.22f, 2.72f, 2.12f), steelMat, false);
            CreateBox("BoathouseSign", harbor.transform, new Vector3(1.23f, 6.35f, 4.6f), new Vector3(0.12f, 0.62f, 4.6f), steelMat, false);
            CreateBox("BoathouseWindow1", harbor.transform, new Vector3(1.24f, 5.75f, 1.8f), new Vector3(0.16f, 1.45f, 2.0f), winMat, false);
            CreateBox("BoathouseWindow2", harbor.transform, new Vector3(1.24f, 5.75f, 7.4f), new Vector3(0.16f, 1.45f, 2.0f), winMat, false);
            CreateBox("BoathouseWindowFrame1", harbor.transform, new Vector3(1.19f, 5.75f, 1.8f), new Vector3(0.16f, 1.66f, 2.2f), darkWoodMat, false);
            CreateBox("BoathouseWindowFrame2", harbor.transform, new Vector3(1.19f, 5.75f, 7.4f), new Vector3(0.16f, 1.66f, 2.2f), darkWoodMat, false);

            // Detailed orange harbor rescue crane with cable
            var cBase = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cBase.transform.SetParent(harbor.transform, false);
            cBase.transform.localPosition = new Vector3(2.8f, 3.55f, len - 4.2f);
            cBase.transform.localScale = new Vector3(1.1f, 0.5f, 1.1f);
            cBase.GetComponent<Renderer>().sharedMaterial = steelMat;
            Destroy(cBase.GetComponent<Collider>());
            var cMast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cMast.transform.SetParent(harbor.transform, false);
            cMast.transform.localPosition = new Vector3(2.8f, 5.6f, len - 4.2f);
            cMast.transform.localScale = new Vector3(0.62f, 4.2f, 0.62f);
            cMast.GetComponent<Renderer>().sharedMaterial = orangeMat;
            Destroy(cMast.GetComponent<Collider>());
            var boom = CreateBox("CraneBoom", harbor.transform, new Vector3(4.4f, 8.2f, len - 2.6f), new Vector3(0.45f, 0.52f, 6.4f), orangeMat, false);
            boom.transform.localRotation = Quaternion.Euler(-25f, 31.5f, 0f);
            var cable = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cable.transform.SetParent(harbor.transform, false);
            cable.transform.localPosition = new Vector3(5.9f, 7.4f, len - 0.5f);
            cable.transform.localScale = new Vector3(0.06f, 4.2f, 0.06f);
            cable.GetComponent<Renderer>().sharedMaterial = steelMat;
            Destroy(cable.GetComponent<Collider>());

            // Hooded warm sodium pier streetlamps
            float[] lampZs = { 9f, 22f, 34f };
            for (int i = 0; i < lampZs.Length; i++)
            {
                float lz = lampZs[i];
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pole.transform.SetParent(harbor.transform, false);
                pole.transform.localPosition = new Vector3(-wid * 0.5f + 0.9f, 6.4f, lz);
                pole.transform.localScale = new Vector3(0.16f, 3.1f, 0.16f);
                pole.GetComponent<Renderer>().sharedMaterial = steelMat;
                Destroy(pole.GetComponent<Collider>());

                CreateBox("LampHood", harbor.transform, new Vector3(-wid * 0.5f + 1.25f, 9.55f, lz), new Vector3(0.85f, 0.18f, 0.55f), steelMat, false);

                var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.transform.SetParent(harbor.transform, false);
                bulb.transform.localPosition = new Vector3(-wid * 0.5f + 1.35f, 9.38f, lz);
                bulb.transform.localScale = new Vector3(0.42f, 0.25f, 0.42f);
                bulb.GetComponent<Renderer>().sharedMaterial = lampMat;
                Destroy(bulb.GetComponent<Collider>());

                var lgo = new GameObject("HarborLamp_" + i);
                lgo.transform.SetParent(harbor.transform, false);
                lgo.transform.localPosition = new Vector3(-wid * 0.5f + 1.35f, 9.0f, lz);
                var light = lgo.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = new Color(1.0f, 0.72f, 0.36f);
                light.range = 28f;
                light.intensity = 16f;
                _harborLights.Add(light);
            }

            // Green pier end beacon on short post
            var bPost = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bPost.transform.SetParent(harbor.transform, false);
            bPost.transform.localPosition = new Vector3(wid * 0.5f - 0.6f, 4.1f, len - 0.6f);
            bPost.transform.localScale = new Vector3(0.24f, 1.8f, 0.24f);
            bPost.GetComponent<Renderer>().sharedMaterial = ProceduralTextures.MakeLitMaterial(new Color(0.12f, 0.52f, 0.30f), 0.45f, 0.4f);
            Destroy(bPost.GetComponent<Collider>());

            var endBeacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            endBeacon.transform.SetParent(harbor.transform, false);
            endBeacon.transform.localPosition = new Vector3(wid * 0.5f - 0.6f, 5.15f, len - 0.6f);
            endBeacon.transform.localScale = Vector3.one * 0.54f;
            endBeacon.GetComponent<Renderer>().sharedMaterial = ProceduralTextures.MakeEmissive(new Color(0.25f, 1.0f, 0.56f), 3.6f);
            Destroy(endBeacon.GetComponent<Collider>());
        }

        private void SpawnChunk(Transform parent, string name, Mesh mesh, List<Matrix4x4> mats, Material mat, float maxDist, bool castShadow)
        {
            if (mats == null || mats.Count == 0) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var combined = ProceduralMeshes.CombineInstances(mesh, mats);
            go.AddComponent<MeshFilter>().sharedMesh = combined;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            _cullChunks.Add(new CullChunk
            {
                Go = go,
                R = mr,
                Bounds = combined.bounds,
                MaxDist = maxDist,
                CastShadow = castShadow
            });
        }

        private static string CellKey(float x, float z, float cell)
        {
            int ix = Mathf.FloorToInt(x / cell);
            int iz = Mathf.FloorToInt(z / cell);
            return ix + "_" + iz;
        }

        /// <summary>
        /// Dense North Sea spruce forest with spatial grid chunking for aggressive view-frustum & distance culling:
        /// only chunks in front of the camera and within range are rendered (behind-camera chunks are disabled).
        /// Small chart: ~2,900 trees. Large exploration chart: ~5,200 trees. Plus shrubs and grass tufts.
        /// </summary>
        private void BuildCoastalTrees()
        {
            var rng = new System.Random(2026);
            Mesh treeTrunk = ProceduralMeshes.CreateSpruceTrunkMesh();
            Mesh foliageA = ProceduralMeshes.CreateSpruceFoliageMesh(314, false);
            Mesh foliageB = ProceduralMeshes.CreateSpruceFoliageMesh(719, false);
            Mesh foliageL = ProceduralMeshes.CreateSpruceFoliageMesh(1337, true);

            var trunkMat = TextureBank.MakeTriplanarStatic("forest_bark", "bark", new Color(0.90f, 0.82f, 0.72f, 1f), 1.25f, 1.45f, 0f, 0.70f, 0.0f, 1.0f, 0.10f, false);
            Material matDeep = TextureBank.MakeFoliage("pine_deep", "Textures/foliage/spruce_branch", "Textures/foliage/spruce_branch_normal",
                new Color(0.84f, 0.96f, 0.86f, 1f), 0.30f, 0.58f, 0.26f, 1.08f, 0.15f, 0.30f);
            Material matNatural = TextureBank.MakeFoliage("pine_natural", "Textures/foliage/fir_branch", "Textures/foliage/fir_branch_normal",
                new Color(1.00f, 1.05f, 0.94f, 1f), 0.30f, 0.66f, 0.28f, 1.08f, 0.16f, 0.30f);
            Material matSunlit = TextureBank.MakeFoliage("pine_sunlit", "Textures/foliage/spruce_branch", "Textures/foliage/spruce_branch_normal",
                new Color(1.13f, 1.10f, 0.88f, 1f), 0.30f, 0.68f, 0.22f, 1.05f, 0.17f, 0.28f);
            Material[] mats = { matDeep, matNatural, matSunlit };

            var buckets = new Dictionary<string, List<Matrix4x4>>();
            var trunkBuckets = new Dictionary<string, List<Matrix4x4>>();
            float cellSize = 90f;
            // Very high forest density: small chart ~5,200 trees; 4.8 km open chart ~14,000 trees.
            float folScale = GameSettings.FoliagePreset == 0 ? 0.55f : (GameSettings.FoliagePreset == 1 ? 1.0f : 1.45f);
            int targetTrees = Mathf.RoundToInt((IsLargeMap ? 14000 : 4800) * folScale);
            int placed = 0;

            // Sample candidates directly around every island (efficient & guarantees dense island coverage)
            int nIsl = _activeIslands.Length;
            float[] area = new float[nIsl];
            float areaSum = 0f;
            for (int i = 0; i < nIsl; i++)
            {
                area[i] = _activeIslands[i].Rx * _activeIslands[i].Rz;
                areaSum += area[i];
            }

            for (int isl = 0; isl < nIsl && placed < targetTrees; isl++)
            {
                Landmass m = _activeIslands[isl];
                if (IsLargeMap && m.Biome == 2) continue; // arid desert islands have no spruce forest
                int quota = Mathf.Max(12, Mathf.RoundToInt(targetTrees * (area[isl] / areaSum) * (m.Biome == 0 ? 1.45f : 0.85f)));
                // Skip tiny satellite islets getting too many trees; moderate for very large unplayable outskirts
                if (m.Rx < 26f) quota = Mathf.Min(quota, 90);
                int got = 0;
                int attempts = quota * 14;
                for (int a = 0; a < attempts && got < quota && placed < targetTrees; a++)
                {
                    float ang = (float)rng.NextDouble() * 6.2831853f;
                    float rr = Mathf.Pow((float)rng.NextDouble(), 0.62f) * 1.22f;
                    float x = m.X + Mathf.Cos(ang) * rr * m.Rx;
                    float z = m.Z + Mathf.Sin(ang) * rr * m.Rz;
                    if (x < -WorldHalf + 14f || x > WorldHalf - 14f || z < -WorldHalf + 14f || z > WorldHalf - 14f) continue;
                    float h = GetTerrainHeight(x, z);
                    if (h < 2.7f || h > 38f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActiveLighthousePos) < 16.5f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActivePierOrigin) < 16f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActiveDropoffPos) < 28f) continue;

                    float sx = Mathf.Abs(GetTerrainHeight(x + 2.2f, z) - h);
                    float sz = Mathf.Abs(GetTerrainHeight(x, z + 2.2f) - h);
                    if (sx > 3.1f || sz > 3.1f) continue;

                    float dens = NoiseMath.Fbm2(x * 0.016f + 9.3f, z * 0.016f - 4.1f, 3);
                    float edge = Mathf.Clamp01((h - 2.7f) / 3.0f);
                    float accept = Mathf.Clamp01((dens - 0.16f) * 4.4f) * (0.62f + 0.38f * edge) * (m.Biome == 0 ? 1.0f : 0.7f);
                    if (rng.NextDouble() > accept) continue;

                    float sc = 0.60f + (float)rng.NextDouble() * 0.90f;
                    if (rng.NextDouble() < 0.16f) sc *= 0.68f;
                    float yaw = (float)(rng.NextDouble() * 360f);
                    float tilt = ((float)rng.NextDouble() - 0.5f) * 3.6f;
                    Quaternion rot = Quaternion.Euler(tilt, yaw, tilt * 0.6f);
                    Vector3 pos = new Vector3(x, h - 0.30f, z);
                    bool detailed = rng.NextDouble() < (IsLargeMap ? 0.06 : 0.10);
                    int variant = detailed ? (placed % 2) : 2;
                    float useSc = variant == 2 ? sc * 1.14f : sc;
                    var mat4 = Matrix4x4.TRS(pos, rot, Vector3.one * useSc);
                    int tint;
                    double tr = rng.NextDouble();
                    if (h > 17f && tr < 0.42) tint = 2;
                    else if (tr < 0.36) tint = 1;
                    else if (tr < 0.68) tint = 0;
                    else tint = 2;

                    string cell = CellKey(x, z, cellSize);
                    string key = cell + "_" + variant + "_" + tint;
                    if (!buckets.TryGetValue(key, out var list)) { list = new List<Matrix4x4>(); buckets[key] = list; }
                    list.Add(mat4);
                    if (!trunkBuckets.TryGetValue(cell, out var tlist)) { tlist = new List<Matrix4x4>(); trunkBuckets[cell] = tlist; }
                    tlist.Add(Matrix4x4.TRS(pos, rot, Vector3.one * sc));
                    placed++;
                    got++;
                }
            }

            foreach (var kv in buckets)
            {
                string[] parts = kv.Key.Split('_');
                int variant = int.Parse(parts[1]);
                int tint = int.Parse(parts[2]);
                Mesh mesh = variant == 0 ? foliageA : (variant == 1 ? foliageB : foliageL);
                float maxDist = variant == 2 ? (IsLargeMap ? 480f : 430f) : (IsLargeMap ? 190f : 200f);
                SpawnChunk(transform, $"Spruce_{variant}_{tint}_{parts[0]}_{parts[3]}", mesh, kv.Value, mats[tint], maxDist, true);
            }
            foreach (var kv in trunkBuckets)
            {
                SpawnChunk(transform, "SpruceTrunks_" + kv.Key, treeTrunk, kv.Value, trunkMat, 150f, true);
            }
        }

        private void BuildUndergrowth()
        {
            var rng = new System.Random(4411);
            Mesh grassMesh = ProceduralMeshes.CreateGrassTuftMesh();
            Mesh shrubMesh = ProceduralMeshes.CreateShrubMesh();

            Material grassMatA = TextureBank.MakeFoliage("undergrowth_grass_a", "Textures/foliage/grass_tuft", "Textures/foliage/grass_tuft_normal",
                new Color(0.98f, 1.06f, 0.88f, 1f), 0.28f, 0.72f, 0.20f, 0.85f, 0.12f, 0.32f);
            Material grassMatB = TextureBank.MakeFoliage("undergrowth_grass_b", "Textures/foliage/grass_tuft", "Textures/foliage/grass_tuft_normal",
                new Color(1.12f, 1.08f, 0.86f, 1f), 0.28f, 0.72f, 0.20f, 0.85f, 0.12f, 0.32f);
            Material shrubMatA = TextureBank.MakeFoliage("undergrowth_shrub_a", "Textures/foliage/shrub_branch", "Textures/foliage/shrub_branch_normal",
                new Color(0.92f, 1.02f, 0.84f, 1f), 0.30f, 0.62f, 0.18f, 0.95f, 0.15f, 0.30f);
            Material shrubMatB = TextureBank.MakeFoliage("undergrowth_shrub_b", "Textures/foliage/shrub_branch", "Textures/foliage/shrub_branch_normal",
                new Color(1.08f, 1.05f, 0.88f, 1f), 0.30f, 0.62f, 0.18f, 0.95f, 0.15f, 0.30f);

            var grassBuckets = new Dictionary<string, List<Matrix4x4>>();
            var shrubBuckets = new Dictionary<string, List<Matrix4x4>>();
            float folScale2 = GameSettings.FoliagePreset == 0 ? 0.5f : (GameSettings.FoliagePreset == 1 ? 1.0f : 1.45f);
            int targetGrass = Mathf.RoundToInt((IsLargeMap ? 11000 : 2600) * folScale2);
            int targetShrub = Mathf.RoundToInt((IsLargeMap ? 5200 : 1200) * folScale2);
            int grassCount = 0, shrubCount = 0;

            int nIsl = _activeIslands.Length;
            float areaSum = 0f;
            float[] area = new float[nIsl];
            for (int i = 0; i < nIsl; i++) { area[i] = _activeIslands[i].Rx * _activeIslands[i].Rz; areaSum += area[i]; }

            for (int isl = 0; isl < nIsl && grassCount < targetGrass; isl++)
            {
                Landmass m = _activeIslands[isl];
                if (m.Peak < 4f) continue;
                if (IsLargeMap && m.Biome == 2) continue; // desert islands: sand only, no grass tufts
                int quota = Mathf.Max(20, Mathf.RoundToInt(targetGrass * (area[isl] / areaSum) * (m.Biome == 0 ? 1.35f : 0.8f)));
                int got = 0;
                for (int a = 0; a < quota * 10 && got < quota && grassCount < targetGrass; a++)
                {
                    float ang = (float)rng.NextDouble() * 6.2831853f;
                    float rr = Mathf.Pow((float)rng.NextDouble(), 0.60f) * 1.22f;
                    float x = m.X + Mathf.Cos(ang) * rr * m.Rx;
                    float z = m.Z + Mathf.Sin(ang) * rr * m.Rz;
                    if (Mathf.Abs(x) > WorldHalf - 16f || Mathf.Abs(z) > WorldHalf - 16f) continue;
                    float h = GetTerrainHeight(x, z);
                    if (h < 2.3f || h > 28.5f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActiveLighthousePos) < 12.5f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActivePierOrigin) < 11.5f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActiveDropoffPos) < 23f) continue;
                    if (Mathf.Abs(GetTerrainHeight(x + 1.5f, z) - h) > 2.0f || Mathf.Abs(GetTerrainHeight(x, z + 1.5f) - h) > 2.0f) continue;
                    float dens = NoiseMath.Fbm2(x * 0.05f + 2f, z * 0.05f + 8f, 3);
                    if (rng.NextDouble() > 0.42f + dens * 0.85f) continue;
                    float sc = 0.80f + (float)rng.NextDouble() * 1.05f;
                    float yaw = (float)(rng.NextDouble() * 360f);
                    var mat4 = Matrix4x4.TRS(new Vector3(x, h - 0.10f, z), Quaternion.Euler((float)(rng.NextDouble() - 0.5) * 10f, yaw, 0f), Vector3.one * sc);
                    int matIdx = grassCount & 1;
                    string key = CellKey(x, z, 55f) + "_" + matIdx;
                    if (!grassBuckets.TryGetValue(key, out var list)) { list = new List<Matrix4x4>(); grassBuckets[key] = list; }
                    list.Add(mat4);
                    grassCount++; got++;
                }
            }

            for (int isl = 0; isl < nIsl && shrubCount < targetShrub; isl++)
            {
                Landmass m = _activeIslands[isl];
                if (m.Peak < 5f) continue;
                int quota = Mathf.Max(10, Mathf.RoundToInt(targetShrub * (area[isl] / areaSum) * (IsLargeMap && m.Biome == 2 ? 0.25f : (m.Biome == 0 ? 1.3f : 0.85f))));
                int got = 0;
                for (int a = 0; a < quota * 10 && got < quota && shrubCount < targetShrub; a++)
                {
                    float ang = (float)rng.NextDouble() * 6.2831853f;
                    float rr = Mathf.Pow((float)rng.NextDouble(), 0.62f) * 1.20f;
                    float x = m.X + Mathf.Cos(ang) * rr * m.Rx;
                    float z = m.Z + Mathf.Sin(ang) * rr * m.Rz;
                    if (Mathf.Abs(x) > WorldHalf - 16f || Mathf.Abs(z) > WorldHalf - 16f) continue;
                    float h = GetTerrainHeight(x, z);
                    if (h < 3.2f || h > 27f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActiveLighthousePos) < 14f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActivePierOrigin) < 14f) continue;
                    if (Vector2.Distance(new Vector2(x, z), ActiveDropoffPos) < 25f) continue;
                    if (Mathf.Abs(GetTerrainHeight(x + 1.8f, z) - h) > 2.5f || Mathf.Abs(GetTerrainHeight(x, z + 1.8f) - h) > 2.5f) continue;
                    float dens = NoiseMath.Fbm2(x * 0.03f + 4f, z * 0.03f - 7f, 3);
                    if (rng.NextDouble() > Mathf.Clamp01((dens - 0.22f) * 2.6f)) continue;
                    float sc = 0.68f + (float)rng.NextDouble() * 1.15f;
                    float yaw = (float)(rng.NextDouble() * 360f);
                    var mat4 = Matrix4x4.TRS(new Vector3(x, h - 0.12f, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(sc, sc * (0.8f + (float)rng.NextDouble() * 0.35f), sc));
                    int matIdx = shrubCount & 1;
                    string key = CellKey(x, z, 75f) + "_" + matIdx;
                    if (!shrubBuckets.TryGetValue(key, out var list)) { list = new List<Matrix4x4>(); shrubBuckets[key] = list; }
                    list.Add(mat4);
                    shrubCount++; got++;
                }
            }

            foreach (var kv in grassBuckets)
            {
                string[] parts = kv.Key.Split('_');
                int matIdx = int.Parse(parts[2]);
                SpawnChunk(transform, "Grass_" + kv.Key, grassMesh, kv.Value, matIdx == 0 ? grassMatA : grassMatB, 88f, false);
            }
            foreach (var kv in shrubBuckets)
            {
                string[] parts = kv.Key.Split('_');
                int matIdx = int.Parse(parts[2]);
                SpawnChunk(transform, "Shrub_" + kv.Key, shrubMesh, kv.Value, matIdx == 0 ? shrubMatA : shrubMatB, 185f, true);
            }
        }

        /// <summary>Frustum + distance culling for all spatially-chunked forest / undergrowth meshes.
        /// Chunks behind the camera or beyond their max draw distance are disabled entirely.</summary>
        private void UpdateChunkCulling()
        {
            if (_cullChunks.Count == 0) return;
            if (_cullCam == null) _cullCam = Camera.main;
            if (_cullCam == null) return;
            GeometryUtility.CalculateFrustumPlanes(_cullCam, _frustumPlanes);
            Vector3 cp = _cullCam.transform.position;
            for (int i = 0; i < _cullChunks.Count; i++)
            {
                var c = _cullChunks[i];
                if (c.Go == null) continue;
                float dist = Vector3.Distance(cp, c.Bounds.center) - c.Bounds.extents.magnitude;
                bool vis;
                if (dist > c.MaxDist * CullScale) vis = false;
                else vis = GeometryUtility.TestPlanesAABB(_frustumPlanes, c.Bounds);
                if (c.R.enabled != vis) c.R.enabled = vis;
                if (vis && c.CastShadow)
                {
                    var want = dist < 85f ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (c.R.shadowCastingMode != want) c.R.shadowCastingMode = want;
                }
            }
        }

        // ---- Lighthouse local construction helpers (local space, origin at tower base centre) ----
        private static GameObject LhMesh(Transform parent, string name, Mesh mesh, Vector3 pos, Material mat, Quaternion? rot = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = shadows;
            mr.receiveShadows = shadows;
            return go;
        }

        private static GameObject LhBox(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, Quaternion? rot = null, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            var mr = go.GetComponent<Renderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            if (!collider) Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject LhCyl(Transform parent, string name, Vector3 pos, float diameter, float height, Material mat, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(diameter, height * 0.5f, diameter);
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            var mr = go.GetComponent<Renderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject LhTube(Transform parent, string name, Vector3 a, Vector3 b, float radius, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            Vector3 d = b - a;
            float len = Mathf.Max(0.01f, d.magnitude);
            go.transform.localPosition = (a + b) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
            go.transform.localScale = new Vector3(radius * 2f, len * 0.5f, radius * 2f);
            var mr = go.GetComponent<Renderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject LhTorus(Transform parent, string name, Vector3 pos, float majorR, float minorR, Material mat, Quaternion? rot = null)
        {
            return LhMesh(parent, name, ProceduralMeshes.CreateTorus(majorR, minorR, 44, 8), pos, mat, rot);
        }

        /// <summary>
        /// Hero coastal lighthouse rebuilt with high-detail geometry: stepped masonry apron, 22 m flared tower with
        /// bespoke 1024x2048 riveted red/white weathered steel PBR map, stone portal doorway, spiralling framed
        /// windows, flared corbel gallery, railings, glazed lantern room with glowing Fresnel lens, verdigris copper
        /// cupola with lightning rod, plus a detailed keeper's cottage with gable roof, chimney, lit windows, solar
        /// array, fog-signal horn and radio mast.
        /// </summary>
        private void BuildLighthouse()
        {
            Vector2 lp = ActiveLighthousePos;
            float groundY = GetTerrainHeight(lp.x, lp.y);
            GameObject lh = new GameObject("Lighthouse");
            lh.transform.SetParent(transform, false);
            lh.transform.position = new Vector3(lp.x, groundY, lp.y);

            var stoneBaseMat = TextureBank.MakeTriplanarStatic("lh_concrete", "concrete", new Color(1.12f, 1.10f, 1.04f, 1f), 0.55f, 1.25f, 0f, 0.80f, 0.02f, 1.0f, 0.20f, false);
            var stoneTrimMat = TextureBank.MakeTriplanarStatic("lh_concrete_trim", "concrete", new Color(0.86f, 0.85f, 0.82f, 1f), 0.85f, 1.10f, 0f, 0.78f, 0.02f, 1.0f, 0.15f, false);
            var towerMat = TextureBank.MakePBR("lighthouse_tower_pbr", "lighthouse", Color.white, new Vector2(1f, 1f),
                normalScale: 1.35f, metalScale: 0.65f, smoothScale: 0.85f, smoothBias: 0.02f, aoStrength: 1.0f, rimStrength: 0.20f, useARM: true);
            var doorMat = TextureBank.MakeTriplanarStatic("lh_door", "metal_plate", new Color(0.07f, 0.20f, 0.24f, 1f), 0.95f, 1.05f, 0.45f, 0.82f, 0.04f, 1.0f, 0.25f, true);
            var railMat = TextureBank.MakeTriplanarStatic("lh_rail", "metal_plate", new Color(0.12f, 0.16f, 0.20f, 1f), 0.95f, 1.05f, 0.80f, 0.92f, 0.04f, 1.0f, 0.32f, true);
            var brassMat = TextureBank.MakeTriplanarStatic("lh_brass", "metal_plate", new Color(0.68f, 0.52f, 0.22f, 1f), 1.0f, 0.85f, 0.95f, 0.86f, 0.04f, 1.0f, 0.30f, true);
            var verdigrisMat = TextureBank.MakeTriplanarStatic("lh_verdigris", "metal_plate", new Color(0.20f, 0.44f, 0.36f, 1f), 0.80f, 1.20f, 0.55f, 0.52f, 0.03f, 1.0f, 0.30f, true);
            var darkFrameMat = TextureBank.MakeTriplanarStatic("lh_darkframe", "metal_plate", new Color(0.10f, 0.12f, 0.15f, 1f), 1.0f, 1.05f, 0.75f, 0.90f, 0.04f, 1.0f, 0.30f, true);
            var lensMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.90f, 0.68f), 3.4f);
            var lensHotMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.95f, 0.80f), 5.6f);
            var glassMat = ProceduralTextures.MakeTransparentLit(new Color(0.45f, 0.68f, 0.72f, 0.26f), 0.95f);
            var winGlassMat = ProceduralTextures.MakeLitMaterial(new Color(0.03f, 0.075f, 0.11f), 0.95f, 0.85f);
            var winLitMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.74f, 0.40f), 2.8f);
            var keeperMat = TextureBank.MakeTriplanarStatic("keeper_wall", "concrete", new Color(1.14f, 1.10f, 1.01f, 1f), 0.58f, 1.10f, 0f, 0.78f, 0.02f, 1.0f, 0.18f, false);
            var keeperTrimMat = TextureBank.MakeTriplanarStatic("keeper_trim", "wood_planks", new Color(0.42f, 0.46f, 0.48f, 1f), 0.9f, 1.10f, 0f, 0.70f, 0.02f, 1.0f, 0.15f, true);
            var keeperRoofMat = TextureBank.MakeTriplanarStatic("keeper_roof", "brick", new Color(1.05f, 0.58f, 0.42f, 1f), 0.75f, 1.30f, 0f, 0.75f, 0.02f, 1.0f, 0.22f, true);

            // 1. Stepped masonry foundation rings (tapered with smooth caps, chamfered profile)
            LhMesh(lh.transform, "ApronLower", ProceduralMeshes.CreateTaperedCylinder(7.9f, 7.6f, 0.62f, 44, true, false), new Vector3(0f, -0.12f, 0f), stoneBaseMat);
            LhMesh(lh.transform, "ApronMid", ProceduralMeshes.CreateTaperedCylinder(6.75f, 6.45f, 1.05f, 44, true, false), new Vector3(0f, 0.46f, 0f), stoneBaseMat);
            LhMesh(lh.transform, "Plinth", ProceduralMeshes.CreateTaperedCylinder(5.60f, 5.30f, 1.15f, 44, true, false), new Vector3(0f, 1.46f, 0f), stoneBaseMat);
            LhMesh(lh.transform, "PlinthCap", ProceduralMeshes.CreateTaperedCylinder(5.36f, 5.18f, 0.28f, 44, true, true), new Vector3(0f, 2.45f, 0f), stoneTrimMat);

            // 2. Tapered riveted steel tower (2.45 -> 24.70, UV mapped bespoke weathered red/white bands texture)
            const float towerBaseY = 2.55f, towerH = 22.15f, rBot = 4.15f, rTop = 2.55f;
            var towerGo = LhMesh(lh.transform, "Tower", ProceduralMeshes.CreateTaperedCylinder(rBot, rTop, towerH, 44, false, false, 1f, 1f), new Vector3(0f, towerBaseY, 0f), towerMat);
            // Painted structural string-course hoops at 1/4, 1/2, 3/4 height
            float[] hoopYs = { 7.9f, 13.6f, 19.3f };
            for (int i = 0; i < hoopYs.Length; i++)
            {
                float hy = hoopYs[i];
                float rr = Mathf.Lerp(rBot, rTop, (hy - towerBaseY) / towerH);
                LhMesh(lh.transform, "TowerHoop_" + i, ProceduralMeshes.CreateTaperedCylinder(rr + 0.09f, rr + 0.05f, 0.26f, 44, true, true), new Vector3(0f, hy, 0f), stoneTrimMat);
            }

            // 3. Entrance portal facing the harbor, with canopy, stone steps, recessed teal steel door & wall lantern
            Vector2 toHarbor = ActiveDropoffPos - lp;
            float doorYaw = Mathf.Atan2(toHarbor.x, toHarbor.y) * Mathf.Rad2Deg;
            var doorRoot = new GameObject("EntrancePortal");
            doorRoot.transform.SetParent(lh.transform, false);
            doorRoot.transform.localRotation = Quaternion.Euler(0f, doorYaw, 0f);
            float rDoor = rBot - 0.05f;
            // stone surround (rounded for arched look)
            LhMesh(doorRoot.transform, "PortalSurround", ProceduralMeshes.CreateRoundedBoxMesh(1.95f, 3.05f, 0.62f, 0.30f, 20, 12), new Vector3(0f, 1.52f, rDoor + 0.06f), stoneTrimMat);
            LhBox(doorRoot.transform, "DoorFrame", new Vector3(0f, 1.34f, rDoor + 0.32f), new Vector3(1.42f, 2.48f, 0.14f), darkFrameMat);
            LhBox(doorRoot.transform, "DoorLeaf", new Vector3(0f, 1.33f, rDoor + 0.40f), new Vector3(1.20f, 2.28f, 0.10f), doorMat);
            LhBox(doorRoot.transform, "DoorInsetL", new Vector3(-0.28f, 1.55f, rDoor + 0.455f), new Vector3(0.44f, 0.92f, 0.04f), darkFrameMat);
            LhBox(doorRoot.transform, "DoorInsetR", new Vector3(0.28f, 1.55f, rDoor + 0.455f), new Vector3(0.44f, 0.92f, 0.04f), darkFrameMat);
            LhCyl(doorRoot.transform, "DoorPortholeRing", new Vector3(0f, 2.10f, rDoor + 0.45f), 0.46f, 0.10f, brassMat, Quaternion.Euler(90f, 0f, 0f));
            LhCyl(doorRoot.transform, "DoorPortholeGlass", new Vector3(0f, 2.10f, rDoor + 0.48f), 0.34f, 0.10f, lensMat, Quaternion.Euler(90f, 0f, 0f));
            LhBox(doorRoot.transform, "DoorHandle", new Vector3(0.44f, 1.28f, rDoor + 0.46f), new Vector3(0.06f, 0.32f, 0.08f), brassMat);
            // small pitched canopy & brackets
            var canopy = LhBox(doorRoot.transform, "DoorCanopy", new Vector3(0f, 3.02f, rDoor + 0.62f), new Vector3(2.30f, 0.14f, 1.10f), railMat, Quaternion.Euler(14f, 0f, 0f));
            LhTube(doorRoot.transform, "CanopyBraceL", new Vector3(-0.95f, 2.42f, rDoor + 0.25f), new Vector3(-0.95f, 2.95f, rDoor + 1.02f), 0.045f, railMat);
            LhTube(doorRoot.transform, "CanopyBraceR", new Vector3(0.95f, 2.42f, rDoor + 0.25f), new Vector3(0.95f, 2.95f, rDoor + 1.02f), 0.045f, railMat);
            // three stone steps down to plinth
            for (int st = 0; st < 3; st++)
                LhBox(doorRoot.transform, "Step_" + st, new Vector3(0f, 2.48f - st * 0.24f, rDoor + 0.55f + st * 0.42f), new Vector3(1.85f + st * 0.32f, 0.24f, 0.55f), stoneTrimMat);
            // wall lantern beside the doorway
            LhBox(doorRoot.transform, "PortalLampArm", new Vector3(-1.22f, 2.55f, rDoor + 0.28f), new Vector3(0.10f, 0.10f, 0.50f), railMat);
            LhBox(doorRoot.transform, "PortalLampHood", new Vector3(-1.22f, 2.58f, rDoor + 0.50f), new Vector3(0.34f, 0.08f, 0.34f), railMat);
            LhBox(doorRoot.transform, "PortalLampGlow", new Vector3(-1.22f, 2.44f, rDoor + 0.50f), new Vector3(0.24f, 0.26f, 0.24f), lensMat);
            var portalLightGo = new GameObject("PortalLampLight");
            portalLightGo.transform.SetParent(doorRoot.transform, false);
            portalLightGo.transform.localPosition = new Vector3(-1.22f, 2.42f, rDoor + 0.62f);
            var portalLight = portalLightGo.AddComponent<Light>();
            portalLight.type = LightType.Point;
            portalLight.color = new Color(1f, 0.78f, 0.45f);
            portalLight.range = 16f;
            portalLight.intensity = 9f;

            // 4. Spiralling framed tower windows (lit & dark)
            (float y, float az, bool lit)[] winDefs = { (6.3f, 35f, true), (10.8f, 150f, false), (15.3f, 262f, true), (19.8f, 10f, false) };
            for (int i = 0; i < winDefs.Length; i++)
            {
                float wy = winDefs[i].y;
                float rr = Mathf.Lerp(rBot, rTop, (wy - towerBaseY) / towerH);
                var wroot = new GameObject("TowerWindow_" + i);
                wroot.transform.SetParent(lh.transform, false);
                wroot.transform.localPosition = new Vector3(0f, wy, 0f);
                wroot.transform.localRotation = Quaternion.Euler(0f, winDefs[i].az, 0f);
                LhBox(wroot.transform, "RecessPanel", new Vector3(0f, 0f, rr + 0.02f), new Vector3(0.95f, 1.55f, 0.12f), stoneTrimMat);
                LhBox(wroot.transform, "Frame", new Vector3(0f, 0f, rr + 0.10f), new Vector3(0.74f, 1.32f, 0.10f), darkFrameMat);
                LhBox(wroot.transform, "Glass", new Vector3(0f, 0f, rr + 0.14f), new Vector3(0.56f, 1.10f, 0.08f), winDefs[i].lit ? winLitMat : winGlassMat);
                LhBox(wroot.transform, "MullionV", new Vector3(0f, 0f, rr + 0.17f), new Vector3(0.055f, 1.12f, 0.06f), darkFrameMat);
                LhBox(wroot.transform, "MullionH", new Vector3(0f, 0.05f, rr + 0.17f), new Vector3(0.58f, 0.055f, 0.06f), darkFrameMat);
                LhBox(wroot.transform, "Sill", new Vector3(0f, -0.74f, rr + 0.16f), new Vector3(1.02f, 0.14f, 0.34f), stoneTrimMat);
                LhBox(wroot.transform, "Lintel", new Vector3(0f, 0.74f, rr + 0.14f), new Vector3(1.02f, 0.16f, 0.30f), stoneTrimMat);
            }

            // 5. Flared corbel gallery, deck, rim & stainless railing (20 stanchions, 3 torus rails)
            LhMesh(lh.transform, "GalleryCorbel", ProceduralMeshes.CreateTaperedCylinder(rTop + 0.02f, 4.28f, 1.10f, 44, false, false), new Vector3(0f, towerBaseY + towerH, 0f), stoneTrimMat);
            LhMesh(lh.transform, "GalleryDeck", ProceduralMeshes.CreateTaperedCylinder(4.42f, 4.42f, 0.40f, 44, true, true), new Vector3(0f, 25.78f, 0f), railMat);
            LhTorus(lh.transform, "GalleryDeckRim", new Vector3(0f, 26.16f, 0f), 4.42f, 0.10f, railMat);
            for (int i = 0; i < 20; i++)
            {
                float a = i / 20f * 6.2831853f;
                Vector3 p = new Vector3(Mathf.Cos(a) * 4.18f, 26.16f, Mathf.Sin(a) * 4.18f);
                LhTube(lh.transform, "GalleryPost_" + i, p, p + Vector3.up * 1.34f, 0.045f, railMat);
            }
            LhTorus(lh.transform, "GalleryRailTop", new Vector3(0f, 27.50f, 0f), 4.18f, 0.060f, railMat);
            LhTorus(lh.transform, "GalleryRailMid", new Vector3(0f, 26.84f, 0f), 4.18f, 0.038f, railMat);
            LhTorus(lh.transform, "GalleryRailLow", new Vector3(0f, 26.28f, 0f), 4.18f, 0.038f, railMat);

            // 6. Lantern room: base drum, brass Fresnel lens with ring stack, transparent glass panes, 10 mullions & rings
            LhMesh(lh.transform, "LanternDrum", ProceduralMeshes.CreateTaperedCylinder(2.58f, 2.74f, 0.62f, 40, true, false), new Vector3(0f, 26.06f, 0f), railMat);
            LhCyl(lh.transform, "LensPedestal", new Vector3(0f, 26.90f, 0f), 2.60f, 0.34f, brassMat);
            LhMesh(lh.transform, "FresnelLensCore", ProceduralMeshes.CreateTaperedCylinder(1.16f, 1.06f, 1.92f, 32, true, true), new Vector3(0f, 27.00f, 0f), lensMat);
            float[] ringYs = { 27.24f, 27.56f, 27.88f, 28.20f, 28.52f, 28.80f };
            for (int i = 0; i < ringYs.Length; i++)
                LhTorus(lh.transform, "FresnelRing_" + i, new Vector3(0f, ringYs[i], 0f), 1.16f - (i % 2) * 0.015f, 0.085f, (i % 2 == 0) ? lensHotMat : brassMat);
            // vertical brass lens ribs
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * 6.2831853f;
                LhTube(lh.transform, "LensRib_" + i, new Vector3(Mathf.Cos(a) * 1.24f, 27.0f, Mathf.Sin(a) * 1.24f), new Vector3(Mathf.Cos(a) * 1.18f, 28.95f, Mathf.Sin(a) * 1.18f), 0.035f, brassMat);
            }
            // glazing panes & mullions
            const int panes = 10;
            for (int i = 0; i < panes; i++)
            {
                float a = (i + 0.5f) / panes * 6.2831853f;
                float aDeg = (i + 0.5f) / panes * 360f;
                var pane = LhBox(lh.transform, "LanternPane_" + i, new Vector3(Mathf.Sin(a) * 2.38f, 28.32f, Mathf.Cos(a) * 2.38f), new Vector3(0.98f, 3.02f, 0.045f), glassMat, Quaternion.Euler(0f, aDeg, 0f));
                pane.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float am = i / (float)panes * 6.2831853f;
                Vector3 mp = new Vector3(Mathf.Sin(am) * 2.40f, 26.68f, Mathf.Cos(am) * 2.40f);
                LhTube(lh.transform, "LanternMullion_" + i, mp, mp + Vector3.up * 3.24f, 0.060f, darkFrameMat);
            }
            LhTorus(lh.transform, "LanternRingBottom", new Vector3(0f, 26.70f, 0f), 2.42f, 0.085f, railMat);
            LhTorus(lh.transform, "LanternRingMid", new Vector3(0f, 28.30f, 0f), 2.42f, 0.042f, railMat);
            LhTorus(lh.transform, "LanternRingTop", new Vector3(0f, 29.92f, 0f), 2.42f, 0.085f, railMat);
            LhMesh(lh.transform, "LanternEaves", ProceduralMeshes.CreateTaperedCylinder(2.62f, 2.48f, 0.40f, 40, true, true), new Vector3(0f, 29.92f, 0f), railMat);

            // warm lantern point light inside roof
            var lanternLightGo = new GameObject("LanternLight");
            lanternLightGo.transform.SetParent(lh.transform, false);
            lanternLightGo.transform.localPosition = new Vector3(0f, 28.2f, 0f);
            var lanternLight = lanternLightGo.AddComponent<Light>();
            lanternLight.type = LightType.Point;
            lanternLight.color = new Color(1f, 0.90f, 0.68f);
            lanternLight.range = 60f;
            lanternLight.intensity = 22f;

            // 7. Weathered verdigris copper cupola dome, vent ball, lightning rod, weathervane & finial
            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "CopperDome";
            dome.transform.SetParent(lh.transform, false);
            dome.transform.localPosition = new Vector3(0f, 30.18f, 0f);
            dome.transform.localScale = new Vector3(4.86f, 3.20f, 4.86f);
            dome.GetComponent<Renderer>().sharedMaterial = verdigrisMat;
            Destroy(dome.GetComponent<Collider>());
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8f * 6.2831853f;
                LhTube(lh.transform, "DomeRib_" + i,
                    new Vector3(Mathf.Cos(a) * 2.40f, 30.24f, Mathf.Sin(a) * 2.40f),
                    new Vector3(Mathf.Cos(a) * 0.44f, 31.78f, Mathf.Sin(a) * 0.44f), 0.045f, verdigrisMat);
            }
            LhCyl(lh.transform, "DomeNeck", new Vector3(0f, 31.86f, 0f), 0.86f, 0.42f, verdigrisMat);
            var ventBall = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ventBall.name = "VentBall";
            ventBall.transform.SetParent(lh.transform, false);
            ventBall.transform.localPosition = new Vector3(0f, 32.30f, 0f);
            ventBall.transform.localScale = Vector3.one * 0.62f;
            ventBall.GetComponent<Renderer>().sharedMaterial = brassMat;
            Destroy(ventBall.GetComponent<Collider>());
            LhCyl(lh.transform, "LightningRod", new Vector3(0f, 33.70f, 0f), 0.085f, 2.90f, brassMat);
            LhBox(lh.transform, "WeatherVaneArm", new Vector3(0f, 33.05f, 0f), new Vector3(1.25f, 0.055f, 0.055f), darkFrameMat);
            LhBox(lh.transform, "WeatherVaneTail", new Vector3(-0.55f, 33.12f, 0f), new Vector3(0.42f, 0.22f, 0.03f), darkFrameMat);

            // 8. Keeper's cottage: stone plinth, rendered walls, gable prism attic, tiled roof slabs, chimney,
            //    framed lit windows, door, porch light, rooftop solar array, fog-signal horn & radio mast.
            Vector2 toHarborN = toHarbor.normalized;
            Vector3 cPos = new Vector3(toHarborN.x * 9.6f, 0f, toHarborN.y * 9.6f);
            var cot = new GameObject("KeeperCottage");
            cot.transform.SetParent(lh.transform, false);
            cot.transform.localPosition = cPos;
            cot.transform.localRotation = Quaternion.Euler(0f, doorYaw + 90f, 0f); // door faces tower / harbor
            // local: X = along facade (5.8), Z = depth (4.4); front = -X
            LhBox(cot.transform, "CottageBase", new Vector3(0f, 0.30f, 0f), new Vector3(7.0f, 0.62f, 5.6f), stoneBaseMat, null, true);
            LhBox(cot.transform, "CottageWalls", new Vector3(0f, 2.02f, 0f), new Vector3(6.0f, 2.96f, 4.5f), keeperMat, null, false);
            float ridgeX = 0f, wallTop = 3.5f, rise = 1.72f, halfSpan = 3.28f, roofOver = 0.42f;
            // triangular gable ends (prism extruded along Z)
            var gableFront = LhMesh(cot.transform, "GableFront", ProceduralMeshes.CreateTriPrism(6.0f, rise, 0.24f), new Vector3(0f, wallTop, -2.25f), keeperMat);
            LhBox(cot.transform, "GableTrimFront", new Vector3(0f, wallTop + rise * 0.5f, -2.27f), new Vector3(0.06f, 0.06f, 0.08f), keeperTrimMat);
            // two sloped roof slabs
            float run = halfSpan, slen = Mathf.Sqrt(run * run + rise * rise) + 0.34f;
            float slantDeg = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            float midY = wallTop + rise * 0.5f;
            var slabR = LhBox(cot.transform, "RoofSlabR", new Vector3(run * 0.5f + 0.05f, midY + 0.13f, 0f), new Vector3(slen, 0.20f, 5.15f), keeperRoofMat, Quaternion.Euler(0f, 0f, slantDeg));
            var slabL = LhBox(cot.transform, "RoofSlabL", new Vector3(-run * 0.5f - 0.05f, midY + 0.13f, 0f), new Vector3(slen, 0.20f, 5.15f), keeperRoofMat, Quaternion.Euler(0f, 0f, -slantDeg));
            LhCyl(cot.transform, "RidgeCap", new Vector3(0f, wallTop + rise + 0.20f, 0f), 0.34f, 5.25f, darkFrameMat, Quaternion.Euler(90f, 0f, 0f));
            LhBox(cot.transform, "FasciaFront", new Vector3(0f, wallTop - 0.06f, -2.45f), new Vector3(6.7f, 0.14f, 0.12f), darkFrameMat);
            LhBox(cot.transform, "FasciaBack", new Vector3(0f, wallTop - 0.06f, 2.45f), new Vector3(6.7f, 0.14f, 0.12f), darkFrameMat);
            // chimney
            LhBox(cot.transform, "Chimney", new Vector3(1.55f, 4.85f, 1.25f), new Vector3(0.82f, 2.20f, 0.82f), stoneTrimMat);
            LhBox(cot.transform, "ChimneyCap", new Vector3(1.55f, 5.98f, 1.25f), new Vector3(1.02f, 0.16f, 1.02f), darkFrameMat);
            LhCyl(cot.transform, "ChimneyPot", new Vector3(1.55f, 6.16f, 1.25f), 0.34f, 0.42f, keeperRoofMat);
            // front door & windows on -X face
            LhBox(cot.transform, "CottageDoorFrame", new Vector3(-3.04f, 1.52f, -0.95f), new Vector3(0.12f, 2.15f, 1.08f), keeperTrimMat);
            LhBox(cot.transform, "CottageDoor", new Vector3(-3.09f, 1.50f, -0.95f), new Vector3(0.10f, 1.98f, 0.86f), doorMat);
            LhBox(cot.transform, "CottageStep", new Vector3(-3.48f, 0.48f, -0.95f), new Vector3(0.80f, 0.36f, 1.40f), stoneBaseMat);
            LhBox(cot.transform, "CottageLampHood", new Vector3(-3.22f, 2.42f, -0.20f), new Vector3(0.36f, 0.08f, 0.28f), darkFrameMat);
            LhBox(cot.transform, "CottageLampGlow", new Vector3(-3.24f, 2.27f, -0.20f), new Vector3(0.22f, 0.24f, 0.20f), lensMat);
            float[] wzs = { 0.55f, 1.55f };
            for (int i = 0; i < wzs.Length; i++)
            {
                LhBox(cot.transform, "CotWinFrame_" + i, new Vector3(-3.04f, 2.15f, wzs[i]), new Vector3(0.12f, 1.12f, 0.86f), keeperTrimMat);
                LhBox(cot.transform, "CotWinGlass_" + i, new Vector3(-3.09f, 2.15f, wzs[i]), new Vector3(0.08f, 0.90f, 0.66f), (i == 0) ? winLitMat : winGlassMat);
                LhBox(cot.transform, "CotWinMullV_" + i, new Vector3(-3.11f, 2.15f, wzs[i]), new Vector3(0.06f, 0.92f, 0.055f), darkFrameMat);
                LhBox(cot.transform, "CotWinMullH_" + i, new Vector3(-3.11f, 2.15f, wzs[i]), new Vector3(0.06f, 0.055f, 0.68f), darkFrameMat);
                LhBox(cot.transform, "CotWinSill_" + i, new Vector3(-3.12f, 1.56f, wzs[i]), new Vector3(0.26f, 0.10f, 1.02f), stoneTrimMat);
            }
            // gable attic round window
            LhCyl(cot.transform, "AtticWinFrame", new Vector3(-3.06f, wallTop + 0.62f, 0f), 0.64f, 0.10f, keeperTrimMat, Quaternion.Euler(0f, 0f, 90f));
            LhCyl(cot.transform, "AtticWinGlass", new Vector3(-3.10f, wallTop + 0.62f, 0f), 0.46f, 0.10f, winLitMat, Quaternion.Euler(0f, 0f, 90f));
            // side window on +Z wall
            LhBox(cot.transform, "CotSideFrame", new Vector3(0.6f, 2.15f, 2.28f), new Vector3(0.95f, 1.10f, 0.12f), keeperTrimMat);
            LhBox(cot.transform, "CotSideGlass", new Vector3(0.6f, 2.15f, 2.33f), new Vector3(0.74f, 0.88f, 0.08f), winGlassMat);
            // cottage interior warm light
            var cotLightGo = new GameObject("CottageLight");
            cotLightGo.transform.SetParent(cot.transform, false);
            cotLightGo.transform.localPosition = new Vector3(-3.8f, 2.4f, 0.8f);
            var cotLight = cotLightGo.AddComponent<Light>();
            cotLight.type = LightType.Point;
            cotLight.color = new Color(1f, 0.72f, 0.40f);
            cotLight.range = 14f;
            cotLight.intensity = 8f;

            // 9. Modern aids to navigation beside cottage: tilted solar array, twin fog-signal horns on pole & VHF mast
            var solarRoot = new GameObject("SolarArray");
            solarRoot.transform.SetParent(cot.transform, false);
            solarRoot.transform.localPosition = new Vector3(1.7f, 4.35f, 0.2f);
            solarRoot.transform.localRotation = Quaternion.Euler(0f, 0f, 34f);
            LhBox(solarRoot.transform, "SolarPanel", Vector3.zero, new Vector3(1.85f, 0.07f, 1.20f), darkFrameMat);
            LhBox(solarRoot.transform, "SolarFrame", new Vector3(0f, -0.04f, 0f), new Vector3(1.98f, 0.05f, 1.32f), ProceduralTextures.MakeLitMaterial(new Color(0.02f, 0.06f, 0.16f), 0.92f, 0.35f));
            // radio mast near cottage corner
            Vector3 mastBase = new Vector3(-1.95f, 3.55f, 1.65f);
            LhCyl(cot.transform, "RadioMast", mastBase + Vector3.up * 2.3f, 0.10f, 4.6f, railMat);
            LhTube(cot.transform, "MastYardA", mastBase + new Vector3(-0.85f, 3.6f, 0f), mastBase + new Vector3(0.85f, 3.6f, 0f), 0.035f, railMat);
            LhTube(cot.transform, "MastYardB", mastBase + new Vector3(0f, 4.2f, -0.65f), mastBase + new Vector3(0f, 4.2f, 0.65f), 0.032f, railMat);
            LhCyl(cot.transform, "MastBeacon", mastBase + new Vector3(0f, 4.72f, 0f), 0.20f, 0.24f, lensHotMat);
            // fog signal horn on short pole at cottage corner facing sea
            LhCyl(cot.transform, "FogSignalPole", new Vector3(2.6f, 1.55f, -1.9f), 0.16f, 2.4f, railMat);
            LhCyl(cot.transform, "FogHornA", new Vector3(2.85f, 2.72f, -1.9f), 0.34f, 0.95f, brassMat, Quaternion.Euler(0f, 0f, 90f));
            LhCyl(cot.transform, "FogHornB", new Vector3(2.85f, 2.30f, -1.9f), 0.28f, 0.80f, brassMat, Quaternion.Euler(0f, 0f, 90f));

            // 9. Solid colliders for apron, tower & cottage
            AddCapsuleCollider(lh.transform, new Vector3(0f, 0.6f, 0f), 7.4f, 2.0f);
            AddCapsuleCollider(lh.transform, new Vector3(0f, 2.0f, 0f), 5.2f, 2.8f);
            AddCapsuleCollider(lh.transform, new Vector3(0f, 13.6f, 0f), 3.6f, 22.0f);

            // 10. Rotating Fresnel Volumetric Twin Beams & spot
            var pivotGo = new GameObject("LighthouseBeamPivot");
            pivotGo.transform.SetParent(lh.transform, false);
            pivotGo.transform.localPosition = new Vector3(0f, 28.2f, 0f);
            LighthouseBeamPivot = pivotGo.transform;

            Shader beamShader = Shader.Find("Stormwatch/VolumetricBeam");
            var beamMat = new Material(beamShader != null ? beamShader : Shader.Find("Sprites/Default"));
            beamMat.SetColor("_Color", new Color(1.0f, 0.94f, 0.74f, 0.24f));
            beamMat.SetFloat("_Intensity", 1.0f);
            beamMat.SetFloat("_EdgeSoft", 2.2f);
            _beamMats.Add(beamMat);

            Mesh coneMesh = CreateConeBeamMesh(0.95f, 14.5f, 175f, 24);
            for (int i = 0; i < 2; i++)
            {
                var b = new GameObject("Beam_" + i);
                b.transform.SetParent(LighthouseBeamPivot, false);
                b.transform.localRotation = Quaternion.Euler(4f, i * 180f, 0f);
                b.AddComponent<MeshFilter>().sharedMesh = coneMesh;
                var bmr = b.AddComponent<MeshRenderer>();
                bmr.sharedMaterial = beamMat;
                bmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var spotGo = new GameObject("LighthouseSpot");
            spotGo.transform.SetParent(LighthouseBeamPivot, false);
            LighthouseSpot = spotGo.AddComponent<Light>();
            LighthouseSpot.type = LightType.Spot;
            LighthouseSpot.color = new Color(1.0f, 0.93f, 0.72f);
            LighthouseSpot.range = 180f;
            LighthouseSpot.spotAngle = 34f;
            LighthouseSpot.intensity = 110f;
        }

        private void BuildChannelBuoys()
        {
            var root = new GameObject("ChannelBuoys");
            root.transform.SetParent(transform, false);
            BuoyDef[] buoyDefs = IsLargeMap ? LargeBuoys : GameConstants.ChannelBuoys;
            for (int i = 0; i < buoyDefs.Length; i++)
            {
                var bd = buoyDefs[i];
                var bGo = new GameObject("Buoy_" + i);
                bGo.transform.SetParent(root.transform, false);
                bGo.transform.position = new Vector3(bd.X, 0f, bd.Z);
                // Kinematic rigidbody + capsule collider so the rescue vessel physically bumps & takes damage
                var bRb = bGo.AddComponent<Rigidbody>();
                bRb.isKinematic = true;
                bRb.useGravity = false;
                var bCol = bGo.AddComponent<CapsuleCollider>();
                bCol.direction = 1;
                bCol.radius = 1.28f;
                bCol.height = 4.0f;
                bCol.center = new Vector3(0f, 1.55f, 0f);

                Color hullCol = bd.Starboard ? new Color(0.11f, 0.56f, 0.30f) : new Color(0.76f, 0.16f, 0.14f);
                Color lightCol = bd.Starboard ? new Color(0.24f, 1.0f, 0.54f) : new Color(1.0f, 0.28f, 0.22f);
                var bodyMat = TextureBank.MakePBR(bd.Starboard ? "buoy_body_green" : "buoy_body_red", "metal_plate", hullCol, new Vector2(2.0f, 2.0f), 1.1f, 0.3f, 0.9f, 0.04f, 1.0f, 0.32f, null, 0f, true, true);
                var lampMat = ProceduralTextures.MakeEmissive(lightCol, 4.0f);

                var baseCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                baseCyl.transform.SetParent(bGo.transform, false);
                baseCyl.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                baseCyl.transform.localScale = new Vector3(2.55f, 0.85f, 2.55f);
                baseCyl.GetComponent<Renderer>().sharedMaterial = bodyMat;
                Destroy(baseCyl.GetComponent<Collider>());

                var midTier = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                midTier.transform.SetParent(bGo.transform, false);
                midTier.transform.localPosition = new Vector3(0f, 0.92f, 0f);
                midTier.transform.localScale = new Vector3(1.8f, 0.75f, 1.8f);
                midTier.GetComponent<Renderer>().sharedMaterial = bodyMat;
                Destroy(midTier.GetComponent<Collider>());

                // 3 angled tripod struts
                for (int k = 0; k < 3; k++)
                {
                    float a = k * 2.094f;
                    var strut = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    strut.transform.SetParent(bGo.transform, false);
                    strut.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.45f, 2.25f, Mathf.Sin(a) * 0.45f);
                    strut.transform.localScale = new Vector3(0.12f, 2.6f, 0.12f);
                    strut.transform.localRotation = Quaternion.Euler(Mathf.Sin(a) * 12f, 0f, -Mathf.Cos(a) * 12f);
                    strut.GetComponent<Renderer>().sharedMaterial = bodyMat;
                    Destroy(strut.GetComponent<Collider>());
                }
                // Metallic radar reflector cube
                var refl = GameObject.CreatePrimitive(PrimitiveType.Cube);
                refl.transform.SetParent(bGo.transform, false);
                refl.transform.localPosition = new Vector3(0f, 3.0f, 0f);
                refl.transform.localScale = Vector3.one * 0.58f;
                refl.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                refl.GetComponent<Renderer>().sharedMaterial = TextureBank.MakePBR("buoy_reflector", "metal_plate", new Color(0.74f, 0.77f, 0.80f, 1f), new Vector2(1f, 1f), 1.0f, 1.0f, 0.95f, 0.04f, 1.0f, 0.35f, null, 0f, true, true);
                Destroy(refl.GetComponent<Collider>());

                var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lamp.transform.SetParent(bGo.transform, false);
                lamp.transform.localPosition = new Vector3(0f, 3.65f, 0f);
                lamp.transform.localScale = Vector3.one * 0.48f;
                var lmr = lamp.GetComponent<Renderer>();
                lmr.sharedMaterial = lampMat;
                Destroy(lamp.GetComponent<Collider>());

                var lgo = new GameObject("BuoyLight");
                lgo.transform.SetParent(bGo.transform, false);
                lgo.transform.localPosition = new Vector3(0f, 3.7f, 0f);
                var lt = lgo.AddComponent<Light>();
                lt.type = LightType.Point;
                lt.color = lightCol;
                lt.range = 18f;
                lt.intensity = 10f;

                _buoys.Add(new BuoyInstance
                {
                    Root = bGo.transform,
                    X = bd.X, Z = bd.Z,
                    Starboard = bd.Starboard,
                    BlinkLight = lt,
                    LampRenderer = lmr,
                    LampMat = lampMat,
                    Phase = i * 1.17f
                });
            }
        }

        private void BuildFreighter()
        {
            var fGo = new GameObject("Freighter_MV_NORDHAVN");
            fGo.transform.SetParent(transform, false);
            fGo.transform.position = new Vector3(ActiveFreighterPos.x, 1.2f, ActiveFreighterPos.y);
            fGo.transform.rotation = Quaternion.Euler(2.5f, GameConstants.FreighterYawDeg, 15.5f); // listing heavily!
            _freighterRoot = fGo.transform;
            // Kinematic rigidbody + solid hull/superstructure colliders so boat cannot sail through the wreck
            var fRb = fGo.AddComponent<Rigidbody>();
            fRb.isKinematic = true;
            fRb.useGravity = false;
            AddBoxCollider(fGo.transform, new Vector3(0f, 2.2f, 1.5f), new Vector3(14.2f, 10.8f, 50f));
            AddBoxCollider(fGo.transform, new Vector3(0f, 11.0f, -17.0f), new Vector3(11.6f, 12.5f, 11.5f));
            AddBoxCollider(fGo.transform, new Vector3(0f, 10.6f, 3.0f), new Vector3(9.6f, 6.0f, 25f));

            // Uniform physical triplanar materials: real rusted steel (2.6m tile), painted bridge plating, 2m corrugated containers (7cm ridges)
            var hullMat = TextureBank.MakeTriplanarStatic("freighter_hull", "rust_metal", new Color(1.16f, 1.06f, 0.96f, 1f), 0.38f, 1.45f, 0.4f, 0.92f, 0.03f, 1.0f, 0.28f, false);
            var deckMat = TextureBank.MakeTriplanarStatic("freighter_deck", "rust_metal", new Color(0.62f, 0.48f, 0.38f, 1f), 0.55f, 1.25f, 0.4f, 0.85f, 0.02f, 1.0f, 0.25f, false);
            var bridgeMat = TextureBank.MakeTriplanarStatic("freighter_bridge", "metal_plate", new Color(0.68f, 0.70f, 0.68f, 1f), 0.85f, 1.15f, 0.18f, 0.85f, 0.03f, 1.0f, 0.28f, true);
            var winMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.72f, 0.30f), 3.5f);
            var darkWinMat = ProceduralTextures.MakeLitMaterial(new Color(0.06f, 0.09f, 0.13f), 0.85f, 0.82f);
            var trimMat = TextureBank.MakeTriplanarStatic("freighter_trim", "metal_plate", new Color(0.22f, 0.26f, 0.30f, 1f), 0.90f, 1.15f, 0.7f, 0.92f, 0.03f, 1.0f, 0.30f, true);
            var whiteBandMat = TextureBank.MakeTriplanarStatic("freighter_white", "metal_plate", new Color(0.86f, 0.86f, 0.84f, 1f), 0.90f, 1.05f, 0.12f, 0.86f, 0.03f, 1.0f, 0.25f, true);
            var blackTopMat = TextureBank.MakeTriplanarStatic("freighter_black", "metal_plate", new Color(0.09f, 0.10f, 0.12f, 1f), 0.90f, 1.05f, 0.22f, 0.82f, 0.02f, 1.0f, 0.25f, true);
            var c1Mat = TextureBank.MakeTriplanarStatic("container_red", "corrugated", new Color(0.64f, 0.18f, 0.13f, 1f), 0.50f, 1.70f, 0.18f, 0.88f, 0.03f, 1.0f, 0.25f, true);
            var c2Mat = TextureBank.MakeTriplanarStatic("container_blue", "corrugated", new Color(0.14f, 0.33f, 0.46f, 1f), 0.50f, 1.70f, 0.18f, 0.88f, 0.03f, 1.0f, 0.25f, true);
            var c3Mat = TextureBank.MakeTriplanarStatic("container_ochre", "corrugated", new Color(0.68f, 0.46f, 0.15f, 1f), 0.50f, 1.70f, 0.18f, 0.88f, 0.03f, 1.0f, 0.25f, true);
            var c4Mat = TextureBank.MakeTriplanarStatic("container_green", "corrugated", new Color(0.19f, 0.37f, 0.27f, 1f), 0.50f, 1.70f, 0.18f, 0.88f, 0.03f, 1.0f, 0.25f, true);
            var lifeboatMat = TextureBank.MakeTriplanarStatic("freighter_lifeboat", "metal_plate", new Color(0.90f, 0.32f, 0.10f, 1f), 0.90f, 1.10f, 0.20f, 0.88f, 0.03f, 1.0f, 0.25f, true);

            // Sculpted flared cargo hull with sharp raked bow (outward verified winding!)
            var hullGo = new GameObject("FreighterSculptedHull");
            hullGo.transform.SetParent(fGo.transform, false);
            hullGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateFreighterHull();
            var hmr = hullGo.AddComponent<MeshRenderer>();
            hmr.sharedMaterial = hullMat;
            hmr.castShadows = true;
            hmr.receiveShadows = true;

            // Fitted recessed weather deck
            CreateBox("Deck", fGo.transform, new Vector3(0f, 6.75f, -3.5f), new Vector3(11.6f, 0.55f, 38f), deckMat, false);

            // Corrugated multi-color shipping containers
            CreateBox("Container1", fGo.transform, new Vector3(-3.2f, 8.4f, 8f), new Vector3(2.7f, 2.75f, 11.2f), c1Mat, false);
            CreateBox("Container2", fGo.transform, new Vector3(0.0f, 8.4f, 8f), new Vector3(2.7f, 2.75f, 11.2f), c2Mat, false);
            CreateBox("Container3", fGo.transform, new Vector3(3.2f, 8.4f, 8f), new Vector3(2.7f, 2.75f, 11.2f), c3Mat, false);
            CreateBox("Container4", fGo.transform, new Vector3(-1.6f, 11.2f, 8f), new Vector3(2.7f, 2.75f, 11.2f), c4Mat, false);
            CreateBox("Container5", fGo.transform, new Vector3(2.8f, 11.2f, 7.5f), new Vector3(2.7f, 2.75f, 11.2f), c1Mat, false);
            CreateBox("Container6", fGo.transform, new Vector3(-2.8f, 8.4f, -4.5f), new Vector3(2.7f, 2.75f, 11.2f), c2Mat, false);
            CreateBox("Container7", fGo.transform, new Vector3(1.2f, 8.4f, -4.5f), new Vector3(2.7f, 2.75f, 11.2f), c1Mat, false);
            // Container corner castings, lashing bridges & cargo deck bulwark/rails for freight-ship silhouette detail
            for (int c = 0; c < 7; c++)
            {
                Vector3 cp = c == 3 ? new Vector3(-1.6f, 11.2f, 8f) : c == 4 ? new Vector3(2.8f, 11.2f, 7.5f)
                    : c == 5 ? new Vector3(-2.8f, 8.4f, -4.5f) : c == 6 ? new Vector3(1.2f, 8.4f, -4.5f)
                    : new Vector3((c - 1) * 3.2f, 8.4f, 8f);
                CreateBox("ContainerRoofRib" + c, fGo.transform, cp + new Vector3(0f, 1.38f, 0f), new Vector3(2.55f, 0.08f, 11.0f), trimMat, false);
                CreateBox("ContainerDoorBar" + c, fGo.transform, cp + new Vector3(0f, 0f, 5.62f), new Vector3(2.5f, 2.5f, 0.06f), trimMat, false);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float bx = side * 5.72f;
                CreateBox("DeckBulwark" + side, fGo.transform, new Vector3(bx, 7.55f, -4f), new Vector3(0.14f, 1.5f, 36f), hullMat, false);
                CreateBox("DeckRailTop" + side, fGo.transform, new Vector3(side * 5.35f, 10.2f, 7f), new Vector3(0.08f, 0.08f, 24f), trimMat, false);
                for (float rz = -4.5f; rz <= 18f; rz += 2.25f)
                    CreateBox("DeckRailPost", fGo.transform, new Vector3(side * 5.35f, 9.45f, rz), new Vector3(0.07f, 1.55f, 0.07f), trimMat, false);
                // Lifeboat davits on bridge wings
                CreateBox("Lifeboat" + side, fGo.transform, new Vector3(side * 8.1f, 13.6f, -16.8f), new Vector3(1.5f, 1.6f, 4.4f), lifeboatMat, false);
                CreateBox("DavitArm" + side, fGo.transform, new Vector3(side * 8.3f, 15.0f, -14.9f), new Vector3(0.14f, 0.14f, 2.6f), trimMat, false);
                CreateBox("DavitArm2" + side, fGo.transform, new Vector3(side * 8.3f, 15.0f, -18.7f), new Vector3(0.14f, 0.14f, 2.6f), trimMat, false);
            }
            CreateBox("ForecastleHatch1", fGo.transform, new Vector3(0f, 7.15f, 20.5f), new Vector3(4.2f, 0.75f, 4.6f), trimMat, false);
            CreateBox("ForecastleHatch2", fGo.transform, new Vector3(0f, 7.15f, 14.8f), new Vector3(4.2f, 0.75f, 4.6f), trimMat, false);
            CreateBox("AnchorWindlass", fGo.transform, new Vector3(0f, 8.0f, 25.2f), new Vector3(3.4f, 1.1f, 1.8f), darkWinMat, false);

            // Weathered multi-tier aft superstructure with cabin windows, trim bands & grounded funnel casing
            CreateBox("Superstructure", fGo.transform, new Vector3(0f, 10.1f, -17.5f), new Vector3(10.6f, 6.4f, 9.6f), bridgeMat, false);
            for (int row = 0; row < 2; row++)
            {
                float wy = 9.4f + row * 2.2f;
                for (int col = -1; col <= 1; col++)
                {
                    CreateBox("SideWinL", fGo.transform, new Vector3(-5.32f, wy, -17.5f + col * 2.6f), new Vector3(0.18f, 0.72f, 1.35f), darkWinMat, false);
                    CreateBox("SideWinR", fGo.transform, new Vector3(5.32f, wy, -17.5f + col * 2.6f), new Vector3(0.18f, 0.72f, 1.35f), darkWinMat, false);
                }
                CreateBox("FrontCabinWin", fGo.transform, new Vector3(0f, wy, -12.68f), new Vector3(7.8f, 0.68f, 0.18f), darkWinMat, false);
            }
            CreateBox("SuperTrim", fGo.transform, new Vector3(0f, 13.35f, -17.5f), new Vector3(11.0f, 0.35f, 10.0f), trimMat, false);
            CreateBox("BridgeDeck", fGo.transform, new Vector3(0f, 14.9f, -16.8f), new Vector3(14.8f, 2.8f, 6.2f), bridgeMat, false);
            CreateBox("BridgeRoofTrim", fGo.transform, new Vector3(0f, 16.4f, -16.8f), new Vector3(15.2f, 0.26f, 6.6f), trimMat, false);
            CreateBox("BridgeWindows", fGo.transform, new Vector3(0f, 15.0f, -13.65f), new Vector3(13.8f, 1.25f, 0.35f), winMat, false);
            CreateBox("BridgeWingL", fGo.transform, new Vector3(-7.42f, 15.0f, -16.8f), new Vector3(0.22f, 1.1f, 3.8f), darkWinMat, false);
            CreateBox("BridgeWingR", fGo.transform, new Vector3(7.42f, 15.0f, -16.8f), new Vector3(0.22f, 1.1f, 3.8f), darkWinMat, false);

            // Radar mast & grounded funnel casing with white/black shipping line bands
            var mastCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mastCyl.transform.SetParent(fGo.transform, false);
            mastCyl.transform.localPosition = new Vector3(0f, 19.8f, -16.5f);
            mastCyl.transform.localScale = new Vector3(0.46f, 7.2f, 0.46f);
            mastCyl.GetComponent<Renderer>().sharedMaterial = TextureBank.MakeTriplanarStatic("freighter_mast", "metal_plate", new Color(0.66f, 0.68f, 0.70f, 1f), 0.90f, 1.05f, 0.8f, 0.92f, 0.03f, 1.0f, 0.30f, true);
            Destroy(mastCyl.GetComponent<Collider>());
            CreateBox("RadarYard", fGo.transform, new Vector3(0f, 22.0f, -16.5f), new Vector3(3.6f, 0.22f, 0.35f), trimMat, false);

            CreateBox("FunnelCasing", fGo.transform, new Vector3(0f, 13.8f, -20.8f), new Vector3(5.2f, 5.2f, 5.6f), bridgeMat, false);
            var funnel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            funnel.transform.SetParent(fGo.transform, false);
            funnel.transform.localPosition = new Vector3(0f, 18.2f, -20.6f);
            funnel.transform.localScale = new Vector3(2.8f, 7.6f, 3.8f);
            funnel.GetComponent<Renderer>().sharedMaterial = c1Mat;
            Destroy(funnel.GetComponent<Collider>());
            var fBandW = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fBandW.transform.SetParent(fGo.transform, false);
            fBandW.transform.localPosition = new Vector3(0f, 19.8f, -20.6f);
            fBandW.transform.localScale = new Vector3(2.86f, 0.9f, 3.86f);
            fBandW.GetComponent<Renderer>().sharedMaterial = whiteBandMat;
            Destroy(fBandW.GetComponent<Collider>());
            var fBandB = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fBandB.transform.SetParent(fGo.transform, false);
            fBandB.transform.localPosition = new Vector3(0f, 22.0f, -20.6f);
            fBandB.transform.localScale = new Vector3(2.92f, 1.5f, 3.92f);
            fBandB.GetComponent<Renderer>().sharedMaterial = blackTopMat;
            Destroy(fBandB.GetComponent<Collider>());

            // Emergency smoke plume emitter positioned at funnel top
            var smokeGo = new GameObject("FreighterSmoke");
            smokeGo.transform.SetParent(fGo.transform, false);
            smokeGo.transform.localPosition = new Vector3(0f, 23.0f, -20.2f);
            var ps = smokeGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 8.5f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(3.4f, 5.2f);
            main.startColor = new Color(0.14f, 0.14f, 0.16f, 0.65f);
            var emit = ps.emission;
            emit.rateOverTime = 12f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 3.2f));
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = -2.8f; vel.y = 3.2f; vel.z = -1.6f;
            var psr = smokeGo.GetComponent<ParticleSystemRenderer>();
            Shader soft = Shader.Find("Stormwatch/SoftAdditive");
            var sMat = new Material(soft != null ? soft : Shader.Find("Sprites/Default"));
            sMat.SetTexture("_BaseMap", ProceduralTextures.SoftSprite);
            psr.material = sMat;

            // Flickering deck distress light
            var dlGo = new GameObject("FreighterDeckLight");
            dlGo.transform.SetParent(fGo.transform, false);
            dlGo.transform.localPosition = new Vector3(0f, 17.5f, -10f);
            var dl = dlGo.AddComponent<Light>();
            dl.type = LightType.Point;
            dl.color = new Color(1.0f, 0.56f, 0.22f);
            dl.range = 65f;
            dl.intensity = 60f;
            _freighterLights.Add(dl);
        }

        private void BuildDropoffRing()
        {
            DropoffZoneVisual = new GameObject("HarborDropoffZone");
            DropoffZoneVisual.transform.SetParent(transform, false);
            DropoffZoneVisual.transform.position = new Vector3(ActiveDropoffPos.x, 0.45f, ActiveDropoffPos.y);

            Shader beamShader = Shader.Find("Stormwatch/VolumetricBeam");
            _dropoffMat = new Material(beamShader != null ? beamShader : Shader.Find("Sprites/Default"));
            _dropoffMat.SetColor("_Color", new Color(0.24f, 0.94f, 0.58f, 0.42f));
            _dropoffMat.SetFloat("_Intensity", 1.4f);
            _dropoffMat.SetFloat("_EdgeSoft", 1.0f);

            var ring = new GameObject("Ring");
            ring.transform.SetParent(DropoffZoneVisual.transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = CreateTorusRing(GameConstants.DropoffRadius * 0.85f, 4.5f, 48);
            var mr = ring.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _dropoffMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            DropoffZoneVisual.SetActive(false);
        }

        private void BuildSeabirds()
        {
            var gullMat = TextureBank.MakeTriplanarStatic("gull_white", "metal_plate", new Color(0.95f, 0.96f, 0.97f, 1f), 1.5f, 0.4f, 0f, 0.55f, 0.03f, 0.0f, 0.0f, true);
            var tipMat = ProceduralTextures.MakeLitMaterial(new Color(0.16f, 0.18f, 0.21f), 0.25f, 0f);
            Mesh wingL = ProceduralMeshes.CreateGullWingMesh(-1f);
            Mesh wingR = ProceduralMeshes.CreateGullWingMesh(1f);
            var bodyMesh = ProceduralMeshes.CreateRoundedBoxMesh(0.26f, 0.22f, 0.86f, 0.75f, 12, 8);
            var root = new GameObject("Seabirds");
            root.transform.SetParent(transform, false);
            var rng = new System.Random(55);

            for (int i = 0; i < 32; i++)
            {
                var bird = new GameObject("Gull_" + i);
                bird.transform.SetParent(root.transform, false);
                bird.transform.localScale = Vector3.one * (0.95f + (float)rng.NextDouble() * 0.45f);

                var body = new GameObject("Body");
                body.transform.SetParent(bird.transform, false);
                body.transform.localPosition = new Vector3(0f, 0f, -0.05f);
                body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
                body.AddComponent<MeshRenderer>().sharedMaterial = gullMat;

                var wl = new GameObject("WingL");
                wl.transform.SetParent(bird.transform, false);
                wl.transform.localPosition = new Vector3(-0.28f, 0.02f, 0.02f);
                wl.AddComponent<MeshFilter>().sharedMesh = wingL;
                wl.AddComponent<MeshRenderer>().sharedMaterial = gullMat;

                var wr = new GameObject("WingR");
                wr.transform.SetParent(bird.transform, false);
                wr.transform.localPosition = new Vector3(0.28f, 0.02f, 0.02f);
                wr.AddComponent<MeshFilter>().sharedMesh = wingR;
                wr.AddComponent<MeshRenderer>().sharedMaterial = gullMat;

                _birds.Add(new BirdInstance
                {
                    Root = bird.transform,
                    WingL = wl.transform,
                    WingR = wr.transform,
                    Center = i < 14 ? ActiveLighthousePos : ActiveSpawnPos,
                    Radius = 20f + (float)rng.NextDouble() * 52f,
                    Speed = 0.22f + (float)rng.NextDouble() * 0.24f,
                    Height = 24f + (float)rng.NextDouble() * 36f,
                    Angle = (float)rng.NextDouble() * 6.283f,
                    Phase = (float)rng.NextDouble() * 6.283f
                });
            }
        }

        private static void AddBoxCollider(Transform parent, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("Collider");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }

        private static void AddCapsuleCollider(Transform parent, Vector3 pos, float radius, float height)
        {
            var go = new GameObject("Collider");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var cc = go.AddComponent<CapsuleCollider>();
            cc.radius = radius;
            cc.height = height;
            cc.direction = 1;
        }

        public void Tick(float time, float dt, WeatherPreset preset, Vector3 boatPos, Vector3 spotPos, Vector3 spotDir, float spotIntensity, Vector3 flarePos, float flareIntensity, bool showDropoff)
        {
            UpdateChunkCulling();
            if (OceanMat != null)
            {
                OceanMat.SetFloat("_WaveTime", time);
                OceanMat.SetVector("_BoatPos", boatPos);
                OceanMat.SetVector("_SpotPos", spotPos);
                OceanMat.SetVector("_SpotDir", spotDir);
                OceanMat.SetFloat("_SpotIntensity", spotIntensity);
                OceanMat.SetVector("_FlarePos", flarePos);
                OceanMat.SetFloat("_FlareIntensity", flareIntensity);
            }

            // Lighthouse rotation
            if (LighthouseBeamPivot != null)
            {
                LighthouseBeamPivot.Rotate(0f, dt * 36f, 0f, Space.Self);
                if (LighthouseSpot != null) LighthouseSpot.intensity = 90f * preset.BeaconBoost;
                for (int i = 0; i < _beamMats.Count; i++)
                    _beamMats[i].SetFloat("_Intensity", preset.BeaconBoost * (preset.IsNight ? 1.35f : 0.72f));
            }

            // Harbor lamps brightness
            for (int i = 0; i < _harborLights.Count; i++)
                _harborLights[i].intensity = preset.IsNight ? 48f : (preset.Id == WeatherId.Fog ? 26f : 12f);

            // Freighter roll in waves + flickering amber deck light
            if (_freighterRoot != null)
            {
                OceanMath.SampleWave(ActiveFreighterPos.x, ActiveFreighterPos.y, time, preset.WaveScale, preset.WaveSpeedScale, 20f, out float fh, out _);
                _freighterRoot.position = new Vector3(ActiveFreighterPos.x, 1.0f + fh * 0.35f, ActiveFreighterPos.y);
                _freighterRoot.rotation = Quaternion.Euler(2.5f + Mathf.Sin(time * 0.55f) * 1.4f, GameConstants.FreighterYawDeg, 15.5f + Mathf.Sin(time * 0.42f) * 2.2f);
            }
            for (int i = 0; i < _freighterLights.Count; i++)
            {
                float flick = 0.75f + 0.25f * Mathf.Sin(time * 9.3f + i);
                _freighterLights[i].intensity = (preset.IsNight ? 110f : 40f) * flick;
            }

            // Bobbing channel buoys riding real waves
            for (int i = 0; i < _buoys.Count; i++)
            {
                var b = _buoys[i];
                float depth = GetWaterDepth(b.X, b.Z);
                OceanMath.SampleWave(b.X, b.Z, time, preset.WaveScale, preset.WaveSpeedScale, depth, out float by, out Vector3 bn);
                b.Root.position = new Vector3(b.X, by - 0.1f, b.Z);
                b.Root.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, bn, 0.75f));

                bool on = Mathf.Sin(time * 2.8f + b.Phase) > 0.32f;
                b.BlinkLight.intensity = on ? 16f * preset.BeaconBoost : 0f;
                b.LampRenderer.enabled = on;
            }

            // Circling seabirds
            for (int i = 0; i < _birds.Count; i++)
            {
                var g = _birds[i];
                g.Angle += g.Speed * dt;
                float x = g.Center.x + Mathf.Cos(g.Angle) * g.Radius;
                float z = g.Center.y + Mathf.Sin(g.Angle) * g.Radius;
                float y = g.Height + Mathf.Sin(time * 0.7f + g.Phase) * 2.6f;
                g.Root.position = new Vector3(x, y, z);
                g.Root.rotation = Quaternion.Euler(0f, -g.Angle * Mathf.Rad2Deg, 12f);
                float flap = Mathf.Sin(time * 6.5f + g.Phase) * 24f;
                g.WingL.localRotation = Quaternion.Euler(0f, 0f, flap);
                g.WingR.localRotation = Quaternion.Euler(0f, 0f, -flap);
            }

            // Harbor return beacon ring
            if (DropoffZoneVisual != null)
            {
                DropoffZoneVisual.SetActive(showDropoff);
                if (showDropoff)
                {
                    OceanMath.SampleWave(ActiveDropoffPos.x, ActiveDropoffPos.y, time, preset.WaveScale, preset.WaveSpeedScale, 10f, out float hy, out _);
                    DropoffZoneVisual.transform.position = new Vector3(ActiveDropoffPos.x, hy + 0.35f, ActiveDropoffPos.y);
                    float pulse = 1.0f + Mathf.Sin(time * 3.5f) * 0.35f;
                    _dropoffMat.SetFloat("_Intensity", pulse * 1.45f);
                }
            }
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool collider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var mr = go.GetComponent<Renderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            if (!collider) Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static Mesh CreateTaperedCylinder(float rBottom, float rTop, float height, int segs)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int y = 0; y <= 1; y++)
            {
                float r = y == 0 ? rBottom : rTop;
                float py = y * height;
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs;
                    float a = u * 6.2831853f;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, py, Mathf.Sin(a) * r));
                    uvs.Add(new Vector2(u, y));
                }
            }
            int row = segs + 1;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i, i1 = i + 1, i2 = i + row, i3 = i + row + 1;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh CreateConeBeamMesh(float rNear, float rFar, float length, int segs)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int y = 0; y <= 1; y++)
            {
                float r = y == 0 ? rNear : rFar;
                float pz = y * length;
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs;
                    float a = u * 6.2831853f;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, pz));
                    uvs.Add(new Vector2(u, y));
                }
            }
            int row = segs + 1;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i, i1 = i + 1, i2 = i + row, i3 = i + row + 1;
                tris.Add(i0); tris.Add(i1); tris.Add(i2);
                tris.Add(i1); tris.Add(i3); tris.Add(i2);
            }
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }

        private static Mesh CreateTorusRing(float radius, float height, int segs)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int y = 0; y <= 1; y++)
            {
                float py = y * height;
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs;
                    float a = u * 6.2831853f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, py, Mathf.Sin(a) * radius));
                    uvs.Add(new Vector2(u, y));
                }
            }
            int row = segs + 1;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i, i1 = i + 1, i2 = i + row, i3 = i + row + 1;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
            var m = new Mesh();
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            return m;
        }
    }
}
