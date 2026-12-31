using System.Collections.Generic;
using Stormwatch.Core;
using Stormwatch.Graphics;
using UnityEngine;

namespace Stormwatch.World
{
    public class RescueTargetItem
    {
        public TargetDef Def;
        public Transform Root;
        public Light StrobeLight;
        public Renderer StrobeMesh;
        public GameObject ZoneRing;
        public float FlareCooldown;
        public bool Rescued;
        public float Progress;
        public Vector3 WorldPos => Root != null ? Root.position : new Vector3(Def.X, 0f, Def.Z);
    }

    public class ActiveFlare
    {
        public GameObject Root;
        public Light Glow;
        public Vector3 Pos;
        public Vector3 Vel;
        public float Life;
        public float MaxLife;
    }

    /// <summary>
    /// Spawns & animates orange inflatable life rafts, blackbox recovery beacons,
    /// rising orange smoke plumes, and sky-arching red distress flares with dynamic lighting on ocean waves.
    /// </summary>
    public class RescueTargets : MonoBehaviour
    {
        public readonly List<RescueTargetItem> Items = new List<RescueTargetItem>();
        public Vector3 BrightestFlarePos { get; private set; }
        public float BrightestFlareIntensity { get; private set; }

        private readonly List<ActiveFlare> _flares = new List<ActiveFlare>();
        private MaritimeAudio _audio;
        private Material _flareMat;
        private Material _smokeMat;
        private Mesh _torusRaft;
        private Mesh _torusBuoy;
        private Mesh _raftCanopy;

        public void Initialize(MaritimeAudio audio)
        {
            _audio = audio;
            _flareMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.24f, 0.12f), 6.5f);
            Shader soft = Shader.Find("Stormwatch/SoftAdditive");
            _smokeMat = new Material(soft != null ? soft : Shader.Find("Sprites/Default"));
            _smokeMat.SetTexture("_BaseMap", ProceduralTextures.SoftSprite);
            _torusRaft = ProceduralMeshes.CreateTorus(1.85f, 0.36f, 22, 9);
            _torusBuoy = ProceduralMeshes.CreateTorus(0.34f, 0.095f, 20, 8);
            _raftCanopy = ProceduralMeshes.CreateRaftCanopyMesh();
        }

        private static GameObject AddMesh(Transform parent, string name, Mesh mesh, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            return go;
        }

        public void SpawnMissionTargets(MissionDef mission)
        {
            ClearTargets();
            foreach (var def in mission.Targets)
            {
                var root = new GameObject("Target_" + def.Id);
                root.transform.SetParent(transform, false);
                root.transform.position = new Vector3(def.X, 0f, def.Z);

                Light strobeLight = null;
                Renderer strobeMesh = null;

                if (def.Kind == "beacon")
                {
                    var bodyMat = TextureBank.MakePBR("beacon_yellow", "metal_plate", new Color(0.95f, 0.74f, 0.10f, 1f), new Vector2(2f, 2f), 1.1f, 0.2f, 0.88f, 0.04f, 1.0f, 0.3f, null, 0f, true, true);
                    var darkTorusMat = TextureBank.MakePBR("beacon_rim", "rubber", new Color(0.16f, 0.18f, 0.22f, 1f), new Vector2(3f, 3f), 1.25f, 0f, 0.6f, 0f, 1.0f, 0.25f, null, 0f, true, true);
                    var cageMat = TextureBank.MakePBR("beacon_steel", "metal_plate", new Color(0.74f, 0.77f, 0.80f, 1f), new Vector2(1.5f, 1.5f), 0.95f, 1.0f, 0.95f, 0.04f, 1.0f, 0.35f, null, 0f, true, true);
                    var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    b.transform.SetParent(root.transform, false);
                    b.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                    b.transform.localScale = new Vector3(2.1f, 1.1f, 2.1f);
                    b.GetComponent<Renderer>().sharedMaterial = bodyMat;
                    Destroy(b.GetComponent<Collider>());
                    AddMesh(root.transform, "FloatTorus", _torusRaft, new Vector3(0f, 0.25f, 0f), Vector3.one * 0.58f, darkTorusMat);

                    var ant = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    ant.transform.SetParent(root.transform, false);
                    ant.transform.localPosition = new Vector3(0f, 2.2f, 0f);
                    ant.transform.localScale = new Vector3(0.18f, 3.0f, 0.18f);
                    ant.GetComponent<Renderer>().sharedMaterial = TextureBank.MakePBR("beacon_steel", "metal_plate", new Color(0.74f, 0.77f, 0.80f, 1f), new Vector2(1.5f, 1.5f), 0.95f, 1.0f, 0.95f, 0.04f, 1.0f, 0.35f, null, 0f, true, true);
                    Destroy(ant.GetComponent<Collider>());

                    // Metallic radar reflector cube
                    var refl = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    refl.transform.SetParent(root.transform, false);
                    refl.transform.localPosition = new Vector3(0f, 2.95f, 0f);
                    refl.transform.localScale = Vector3.one * 0.72f;
                    refl.GetComponent<Renderer>().sharedMaterial = cageMat;
                    Destroy(refl.GetComponent<Collider>());

                    var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    sp.transform.SetParent(root.transform, false);
                    sp.transform.localPosition = new Vector3(0f, 3.72f, 0f);
                    sp.transform.localScale = Vector3.one * 0.55f;
                    strobeMesh = sp.GetComponent<Renderer>();
                    strobeMesh.sharedMaterial = ProceduralTextures.MakeEmissive(new Color(0.25f, 0.88f, 1.0f), 4.2f);
                    Destroy(sp.GetComponent<Collider>());

                    var lg = new GameObject("BeaconLight");
                    lg.transform.SetParent(root.transform, false);
                    lg.transform.localPosition = new Vector3(0f, 3.7f, 0f);
                    strobeLight = lg.AddComponent<Light>();
                    strobeLight.type = LightType.Point;
                    strobeLight.color = new Color(0.25f, 0.88f, 1.0f);
                    strobeLight.range = 32f;
                    strobeLight.intensity = 18f;
                }
                else
                {
                    // Realistic double-torus orange inflatable SAR life raft w/ arched ribbed canopy & SOLAS white band!
                    var raftMat = TextureBank.MakePBR("raft_pontoon", "rubber", new Color(0.92f, 0.24f, 0.05f, 1f), new Vector2(4f, 4f), 1.3f, 0f, 0.62f, 0.02f, 1.0f, 0.30f, null, 0f, true, true);
                    var canopyMat = TextureBank.MakePBR("raft_canopy", "rubber", new Color(0.95f, 0.27f, 0.06f, 1f), new Vector2(4f, 4f), 1.2f, 0f, 0.66f, 0.02f, 1.0f, 0.30f, null, 0f, true, true);
                    var darkRimMat = TextureBank.MakePBR("raft_rim", "rubber", new Color(0.14f, 0.16f, 0.19f, 1f), new Vector2(3f, 3f), 1.25f, 0f, 0.55f, 0f, 1.0f, 0.25f, null, 0f, true, true);
                    var tapeMat = TextureBank.MakePBR("raft_tape", "metal_plate", new Color(0.94f, 0.96f, 0.98f, 1f), new Vector2(2f, 2f), 0.9f, 0.1f, 0.86f, 0.04f, 1.0f, 0.3f, null, 0f, true, true);

                    AddMesh(root.transform, "PontoonRing", _torusRaft, new Vector3(0f, 0.24f, 0f), Vector3.one, raftMat);
                    AddMesh(root.transform, "BaseCollar", _torusRaft, new Vector3(0f, 0.68f, 0f), new Vector3(0.98f, 0.90f, 0.98f), darkRimMat);
                    AddMesh(root.transform, "Canopy", _raftCanopy, new Vector3(0f, 0.78f, 0f), Vector3.one, canopyMat);
                    var band = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    band.transform.SetParent(root.transform, false);
                    band.transform.localPosition = new Vector3(0f, 1.48f, 0f);
                    band.transform.localScale = new Vector3(3.2f, 0.22f, 0.22f);
                    band.GetComponent<Renderer>().sharedMaterial = tapeMat;
                    Destroy(band.GetComponent<Collider>());

                    var sp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    sp.transform.SetParent(root.transform, false);
                    sp.transform.localPosition = new Vector3(0f, 2.32f, 0f);
                    sp.transform.localScale = Vector3.one * 0.42f;
                    strobeMesh = sp.GetComponent<Renderer>();
                    strobeMesh.sharedMaterial = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.35f, 0.15f), 4.2f);
                    Destroy(sp.GetComponent<Collider>());

                    var lg = new GameObject("RaftLight");
                    lg.transform.SetParent(root.transform, false);
                    lg.transform.localPosition = new Vector3(0f, 2.45f, 0f);
                    strobeLight = lg.AddComponent<Light>();
                    strobeLight.type = LightType.Point;
                    strobeLight.color = new Color(1.0f, 0.36f, 0.14f);
                    strobeLight.range = 32f;
                    strobeLight.intensity = 18f;

                    AddOrangeSmoke(root.transform);
                }

                // Glowing proximity rescue ring
                var ring = new GameObject("RescueRing");
                ring.transform.SetParent(root.transform, false);
                ring.transform.localPosition = new Vector3(0f, 0.4f, 0f);
                ring.AddComponent<MeshFilter>().sharedMesh = CreateRing(def.Kind == "freighter" ? 22f : 15f, 2.6f, 32);
                Shader bs = Shader.Find("Stormwatch/VolumetricBeam");
                var rm = new Material(bs != null ? bs : Shader.Find("Sprites/Default"));
                rm.SetColor("_Color", def.Kind == "beacon" ? new Color(0.28f, 0.88f, 1.0f, 0.32f) : new Color(1.0f, 0.48f, 0.18f, 0.32f));
                rm.SetFloat("_EdgeSoft", 0.8f);
                rm.SetFloat("_Intensity", 1.15f);
                var rmr = ring.AddComponent<MeshRenderer>();
                rmr.sharedMaterial = rm;
                rmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                Items.Add(new RescueTargetItem
                {
                    Def = def,
                    Root = root.transform,
                    StrobeLight = strobeLight,
                    StrobeMesh = strobeMesh,
                    ZoneRing = ring,
                    FlareCooldown = 1.8f + Random.value * 4.5f,
                    Rescued = false,
                    Progress = 0f,
                });
            }
        }

        private void AddOrangeSmoke(Transform parent)
        {
            var go = new GameObject("OrangeSmoke");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 8.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startColor = new Color(1.0f, 0.42f, 0.14f, 0.56f);
            var emit = ps.emission;
            emit.rateOverTime = 7.5f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 3.6f));
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = -2.2f; vel.y = 4.6f; vel.z = -1.2f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(1.0f, 0.38f, 0.12f), 0f), new GradientColorKey(new Color(0.95f, 0.52f, 0.28f), 1f) },
                new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.material = _smokeMat;
        }

        private void LaunchFlare(Vector3 origin)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "DistressFlare";
            go.transform.SetParent(transform, false);
            go.transform.position = origin + Vector3.up * 2.5f;
            go.transform.localScale = Vector3.one * 0.95f;
            go.GetComponent<Renderer>().sharedMaterial = _flareMat;
            Destroy(go.GetComponent<Collider>());

            var lgo = new GameObject("FlarePointLight");
            lgo.transform.SetParent(go.transform, false);
            var lt = lgo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = new Color(1.0f, 0.24f, 0.10f);
            lt.range = 120f;
            lt.intensity = 150f;

            _flares.Add(new ActiveFlare
            {
                Root = go,
                Glow = lt,
                Pos = origin + Vector3.up * 2.5f,
                Vel = new Vector3((Random.value - 0.5f) * 6f, 24f + Random.value * 5f, (Random.value - 0.5f) * 6f),
                Life = 0f,
                MaxLife = 6.2f
            });

            if (_audio != null) _audio.PlayFlareLaunch();
        }

        public void Tick(float time, float dt, WeatherPreset preset)
        {
            BrightestFlareIntensity = 0f;

            for (int i = 0; i < Items.Count; i++)
            {
                var item = Items[i];
                if (item.Rescued) continue;

                float depth = ArchipelagoWorld.GetWaterDepth(item.Def.X, item.Def.Z);
                OceanMath.SampleWave(item.Def.X, item.Def.Z, time, preset.WaveScale, preset.WaveSpeedScale, depth, out float y, out Vector3 n);
                item.Root.position = new Vector3(item.Def.X, y, item.Def.Z);
                item.Root.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, n, 0.72f));

                bool on = Mathf.Repeat(time * 2.2f + i * 0.7f, 1f) < 0.3f;
                if (item.StrobeLight != null) item.StrobeLight.intensity = on ? 28f * preset.BeaconBoost : 0f;
                if (item.StrobeMesh != null) item.StrobeMesh.enabled = on;

                item.FlareCooldown -= dt;
                if (item.FlareCooldown <= 0f)
                {
                    item.FlareCooldown = item.Def.FlareInterval + Random.value * 3.5f;
                    LaunchFlare(item.Root.position);
                }
            }

            // Update sky-arching parachute distress flares
            for (int i = _flares.Count - 1; i >= 0; i--)
            {
                var f = _flares[i];
                f.Life += dt;
                if (f.Life >= f.MaxLife)
                {
                    Destroy(f.Root);
                    _flares.RemoveAt(i);
                    continue;
                }
                // Parachute drag keeps flare suspended high illuminating waves!
                f.Vel.y -= (f.Vel.y > 0f ? 9.8f : 1.8f) * dt;
                f.Vel.x *= (1f - 0.35f * dt);
                f.Vel.z *= (1f - 0.35f * dt);
                f.Pos += f.Vel * dt;
                f.Root.transform.position = f.Pos;

                float fade = 1f - NoiseMath.SmoothStep(f.MaxLife - 1.5f, f.MaxLife, f.Life);
                float flicker = 0.85f + 0.15f * Mathf.Sin(f.Life * 26f);
                f.Glow.intensity = 170f * fade * flicker * (preset.IsNight ? 1.6f : 1.0f);

                float oceanStrength = fade * flicker * (preset.IsNight ? 2.4f : 0.9f);
                if (oceanStrength > BrightestFlareIntensity)
                {
                    BrightestFlareIntensity = oceanStrength;
                    BrightestFlarePos = f.Pos;
                }
            }
        }

        public void ClearTargets()
        {
            for (int i = 0; i < Items.Count; i++)
                if (Items[i].Root != null) Destroy(Items[i].Root.gameObject);
            Items.Clear();

            for (int i = 0; i < _flares.Count; i++)
                if (_flares[i].Root != null) Destroy(_flares[i].Root);
            _flares.Clear();
            BrightestFlareIntensity = 0f;
        }

        private static Mesh CreateRing(float radius, float height, int segs)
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
