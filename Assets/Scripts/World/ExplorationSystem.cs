using System.Collections.Generic;
using Stormwatch.Core;
using Stormwatch.Graphics;
using Stormwatch.Sim;
using UnityEngine;

namespace Stormwatch.World
{
    public class ExplorationSite
    {
        public string Name;
        public string Kind;
        public string Desc;
        public Vector2 Pos;
        public float BaseY;
        public float Radius = 30f;
        public float BobAmp = 1f;
        public Transform Root;
        public GameObject Beacon;
        public Light BeaconLight;
        public Renderer LampRenderer;
        public Material LampMat;
        public float Phase;
        public float Progress;
        public bool Discovered;
        public bool LandBased;
        public int Index;
        public Vector3 LastWorldPos;
    }

    /// <summary>
    /// Large-chart exploration gameplay: 28 hand-placed discoverable sites (shipwrecks, abandoned oil platforms,
    /// ancient watchtower ruins, stilt fishing shacks, research buoys, floating salvage crates, crashed seaplane),
    /// each with unique procedural 3D structures, beacon columns, bobbing float animation, discovery tracking,
    /// radio lore messages, radar blips and world markers.
    /// </summary>
    public class ExplorationSystem : MonoBehaviour
    {
        public readonly List<ExplorationSite> Sites = new List<ExplorationSite>();
        public int DiscoveredCount { get; private set; }
        public int Total => Sites.Count;
        public ExplorationSite NearestSite { get; private set; }
        public float NearestDist { get; private set; } = 99999f;
        /// <summary>Gallery/test helper: keep every site active regardless of boat distance.</summary>
        public bool ShowcaseAll { get; set; }

        private Material _wood, _woodDark, _steel, _rust, _stone, _orange, _yellow, _white, _rock, _redLamp, _warmLamp, _greenLamp, _black;
        private Material _beaconMat;
        private Mesh _beaconMesh;
        private bool _built;

        private static readonly string[][] SiteDefs = new string[][]
        {
            // kind, name, desc, x, z
            new[]{"wreck","沉船「海鷗號」殘骸","一艘半沉木殼漁船，龍骨仍露出水面。","-140","70"},
            new[]{"wreck","北灣貨輪殘骸","斷裂的鐵殼貨輪，貨艙已被海水淹沒。","90","-275"},
            new[]{"wreck","東岬雙桅帆船","古老雙桅船的船艏斜插入礁石。","305","105"},
            new[]{"wreck","西礁捕鯨船遺骸","木肋外露的捕鯨船，纜繩仍纏在桅杆上。","-355","305"},
            new[]{"wreck","南沙貨船殘骸","擱淺多年的沿海貨船，船尾已斷裂。","155","435"},
            new[]{"wreck","霧灣沉船墓場","兩艘沉船並列，是舊航道最危險的暗礁。","-425","-265"},

            new[]{"oilrig","廢棄鑽油平台「北海七號」","鋼架平台與井架仍亮著微弱警示燈。","520","175"},
            new[]{"oilrig","科研鑽井平台「極光」","退役海上平台，直升機坪仍清晰可見。","-565","255"},

            new[]{"ruin","石砌古燈塔遺跡","數百年前的守望塔，只剩半截石牆。","-125","-35"},
            new[]{"ruin","維京石屋遺址","長滿苔蘚的圓形石屋基座。","95","-60"},
            new[]{"ruin","東島修道院殘牆","石拱門與倒塌的鐘樓。","230","65"},
            new[]{"ruin","西岬古烽火台","面向西海的古代烽火台遺址。","-515","120"},

            new[]{"shack","北島高腳漁屋","漁民搭建的紅色高腳木屋，仍亮著燈。","-200","-345"},
            new[]{"shack","南灣漁棚","漂流木搭成的小漁棚，掛著漁網。","150","220"},
            new[]{"shack","東南鮑魚養殖棚","平靜海灣中的作業棚屋。","340","360"},
            new[]{"shack","霧礁避風小屋","供遇險漁民暫避風浪的高腳小屋。","-200","405"},

            new[]{"buoy","海洋氣象研究浮標 A7","太陽能氣象站，持續回傳海浪數據。","-30","-160"},
            new[]{"buoy","深海聲納浮標 S3","監聽北方海溝的聲納科研浮標。","180","-335"},
            new[]{"buoy","東海潮汐監測站","記錄潮汐與海流的黃色大型浮標。","400","-60"},
            new[]{"buoy","西海生態浮標 E2","附設水質感應器的科研浮標。","-300","80"},
            new[]{"buoy","中央航道導航浮台","指引群島間狹窄水道的導航站。","80","-80"},

            new[]{"salvage","漂流打撈箱 #1","貼有橙色標記的漂流補給箱。","0","40"},
            new[]{"salvage","漂流打撈箱 #2","海難船隻遺下的密封物資箱。","120","125"},
            new[]{"salvage","漂流打撈箱 #3","隨洋流漂來的橙色貨箱。","-90","285"},
            new[]{"salvage","漂流打撈箱 #4","綁有閃燈的緊急打撈箱。","260","-60"},
            new[]{"salvage","漂流打撈箱 #5","漂流多日的醫療補給箱。","-465","0"},

            new[]{"plane","失事水上飛機殘骸","機翼折斷的舊水上飛機，半沉於淺灘。","170","-20"},
            new[]{"plane","北灣偵察機殘骸","二戰時期的水上偵察機殘骸。","-60","-345"},
            new[]{"wreck","北極星號貨輪殘骸","遠北冰海邊緣的鏽蝕貨輪。","-1150","-1250"},
            new[]{"wreck","群島快線渡輪殘骸","擱淺於東北航道的渡輪。","1250","-1050"},
            new[]{"wreck","南十字捕蟹船","白令海式捕蟹船，船身斷成兩截。","-980","1380"},
            new[]{"wreck","舊海軍拖船殘骸","二戰時期的海軍拖船。","1650","1320"},
            new[]{"oilrig","廢棄鑽油平台「海神三號」","遠海鋼架平台，警示燈仍亮。","-1750","1050"},
            new[]{"oilrig","天然氣平台「深海星」","退役天然氣開採平台。","1480","-1680"},
            new[]{"ruin","遠東神廟石柱遺址","海邊古文明的神廟石柱。","920","-380"},
            new[]{"ruin","北境巨石陣","風雪中的圓形巨石陣。","-680","-1880"},
            new[]{"ruin","南方燈塔古堡","南方島嶼上的古堡殘牆。","-1180","330"},
            new[]{"ruin","海盜堡壘遺址","俯瞰海峽的古老堡壘。","560","1540"},
            new[]{"shack","雪霧島高腳漁屋","北方島嶼的紅色漁屋。","-1880","-720"},
            new[]{"shack","東礁鮑魚棚","東部外礁的作業棚屋。","2020","320"},
            new[]{"shack","南海群島避風屋","南方群島的避風小屋。","-440","1980"},
            new[]{"shack","西南漂流屋","西南群島的高腳木屋。","-2040","-300"},
            new[]{"buoy","遠程氣象浮標 A9","北冰洋氣象監測網絡節點。","-320","-1820"},
            new[]{"buoy","深海浮標 D7","位於 40 米深海盆的科研浮標。","1020","-1280"},
            new[]{"buoy","東海潮汐站 T5","東部海盆的黃色大型浮標。","1880","-440"},
            new[]{"buoy","南方生態浮標 S9","珊瑚礁區的水質監測浮標。","880","1320"},
            new[]{"buoy","西海聲納浮標 W4","西部海溝的聲納浮標。","-1520","-80"},
            new[]{"salvage","漂流打撈箱 #6","遠北漂流的補給箱。","-1560","-1520"},
            new[]{"salvage","漂流打撈箱 #7","東北海域的密封物資箱。","1680","-720"},
            new[]{"salvage","漂流打撈箱 #8","南部漂流醫療箱。","-640","1580"},
            new[]{"salvage","漂流打撈箱 #9","西南海域的緊急補給箱。","-1820","640"},
            new[]{"salvage","漂流打撈箱 #10","中央海峽的漂流貨箱。","1120","420"},
            new[]{"plane","北方偵察機殘骸","極北海域的失事偵察機。","-1420","-780"},
            new[]{"plane","東海郵政水上飛機","半沉的古董水上飛機。","2020","1120"},
            new[]{"plane","南海搜救機殘骸","曾參與搜救任務的老式飛機。","-360","1240"},
            new[]{"plane","西海貨機殘骸","迫降於西海的雙引擎運輸機。","-2040","960"},
        };

        public void Build(bool largeMap)
        {
            Clear();
            if (!largeMap) return;

            _wood = TextureBank.MakeTriplanarStatic("exp_wood", "wood_planks", new Color(0.72f, 0.62f, 0.50f, 1f), 0.70f, 1.20f, 0f, 0.72f, 0.02f, 1.0f, 0.12f, false);
            _woodDark = TextureBank.MakeTriplanarStatic("exp_wooddark", "wood_planks", new Color(0.42f, 0.34f, 0.26f, 1f), 0.70f, 1.20f, 0f, 0.66f, 0.02f, 1.0f, 0.10f, false);
            _steel = TextureBank.MakeTriplanarStatic("exp_steel", "metal_plate", new Color(0.62f, 0.66f, 0.70f, 1f), 0.85f, 1.10f, 0.85f, 0.92f, 0.03f, 1.0f, 0.30f, true);
            _rust = TextureBank.MakeTriplanarStatic("exp_rust", "rust_metal", new Color(1.12f, 1.0f, 0.90f, 1f), 0.55f, 1.35f, 0.35f, 0.88f, 0.02f, 1.0f, 0.25f, false);
            _stone = TextureBank.MakeTriplanarStatic("exp_stone", "concrete", new Color(0.94f, 0.90f, 0.82f, 1f), 0.55f, 1.25f, 0f, 0.82f, 0.02f, 1.0f, 0.18f, false);
            _orange = TextureBank.MakeTriplanarStatic("exp_orange", "metal_plate", new Color(0.94f, 0.34f, 0.09f, 1f), 0.85f, 1.0f, 0.2f, 0.88f, 0.04f, 1.0f, 0.28f, true);
            _yellow = TextureBank.MakeTriplanarStatic("exp_yellow", "metal_plate", new Color(0.95f, 0.74f, 0.10f, 1f), 0.85f, 1.0f, 0.2f, 0.88f, 0.04f, 1.0f, 0.28f, true);
            _white = TextureBank.MakeTriplanarStatic("exp_white", "metal_plate", new Color(0.90f, 0.92f, 0.94f, 1f), 0.85f, 1.0f, 0.15f, 0.86f, 0.04f, 1.0f, 0.26f, true);
            _black = TextureBank.MakeTriplanarStatic("exp_black", "rubber", new Color(0.12f, 0.13f, 0.15f, 1f), 1.0f, 1.2f, 0f, 0.6f, 0f, 1.0f, 0.2f, true);
            _rock = TextureBank.MakeTriplanarRock("exp_rock", "shore_rock", new Color(1.05f, 1.08f, 1.12f, 1f), 0.30f, 1.4f, 1f, 0.95f, 0.02f, 0f);
            _redLamp = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.16f, 0.10f), 4.5f);
            _warmLamp = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.72f, 0.34f), 4.0f);
            _greenLamp = ProceduralTextures.MakeEmissive(new Color(0.25f, 1.0f, 0.55f), 4.0f);
            _beaconMat = new Material(Shader.Find("Stormwatch/VolumetricBeam") ?? Shader.Find("Sprites/Default"));
            _beaconMat.SetColor("_Color", new Color(1.0f, 0.78f, 0.22f, 0.34f));
            _beaconMat.SetFloat("_Intensity", 1.1f);
            _beaconMat.SetFloat("_EdgeSoft", 1.4f);
            _beaconMesh = CreateBeaconMesh(0.85f, 34f);

            // Generate 44 extra open-world discovery points around islands for multi-hour exploration (total ~100)
            var defs = new List<string[]>(SiteDefs);
            var genRng = new System.Random(4242);
            string[] genKinds = { "salvage", "buoy", "wreck", "plane", "shack", "salvage", "buoy" };
            for (int g = 0; g < 44; g++)
            {
                string kind = genKinds[g % genKinds.Length];
                float gx = (float)(genRng.NextDouble() * 4200 - 2100), gz = (float)(genRng.NextDouble() * 4200 - 2100);
                Vector2 gp = kind == "shack"
                    ? FindShore(gx, gz, 1.0f, 5.0f)
                    : FindWater(gx, gz, kind == "buoy" ? 9f : 4.5f, 120f);
                string nm, ds;
                switch (kind)
                {
                    case "salvage": nm = $"漂流打撈箱 #{11 + g}"; ds = "隨洋流漂來的密封補給箱，綁有閃燈標記。"; break;
                    case "buoy": nm = $"科研浮標 M{10 + g}"; ds = "海洋監測網絡的自動氣象浮標。"; break;
                    case "wreck": nm = $"無名沉船 #{g + 1}"; ds = "被遺忘在群島之間的舊木船殘骸。"; break;
                    case "plane": nm = $"水上飛機殘骸 #{g + 1}"; ds = "緊急迫降後沉沒的小型水上飛機。"; break;
                    default: nm = $"孤島漁棚 #{g + 1}"; ds = "廢棄的高腳漁棚，仍留著漁網。"; break;
                }
                defs.Add(new[] { kind, nm, ds, gp.x.ToString(System.Globalization.CultureInfo.InvariantCulture), gp.y.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }

            var root = new GameObject("ExplorationSites");
            root.transform.SetParent(transform, false);
            int idx = 0;
            foreach (var d in defs)
            {
                string kind = d[0];
                float px = float.Parse(d[3], System.Globalization.CultureInfo.InvariantCulture);
                float pz = float.Parse(d[4], System.Globalization.CultureInfo.InvariantCulture);
                Vector2 pos;
                bool onLand = kind == "ruin";
                if (onLand) pos = FindShore(px, pz, 2.2f, 5.2f);
                else pos = FindWater(px, pz, kind == "oilrig" ? 12f : 5.5f, kind == "oilrig" ? 55f : 36f);
                float depth = ArchipelagoWorld.GetWaterDepth(pos.x, pos.y);
                float terrainH = ArchipelagoWorld.GetTerrainHeight(pos.x, pos.y);

                var site = new ExplorationSite
                {
                    Name = d[1], Kind = kind, Desc = d[2], Pos = pos,
                    BaseY = 0f,
                    Radius = kind == "oilrig" ? 48f : (onLand ? 42f : 31f),
                    BobAmp = (kind == "oilrig" || onLand) ? 0f : (kind == "buoy" ? 0.8f : 0.65f),
                    Phase = idx * 1.31f,
                    LandBased = onLand,
                };
                var go = new GameObject("Site_" + idx + "_" + kind);
                go.transform.SetParent(root.transform, false);
                site.Root = go.transform;
                float y0 = onLand ? terrainH : 0f;
                go.transform.position = new Vector3(pos.x, y0, pos.y);

                switch (kind)
                {
                    case "wreck": BuildWreck(go.transform, idx); break;
                    case "oilrig": BuildOilRig(go.transform, idx); break;
                    case "ruin": BuildRuin(go.transform, terrainH, idx); break;
                    case "shack": BuildShack(go.transform, idx); break;
                    case "buoy": BuildResearchBuoy(go.transform, idx); break;
                    case "salvage": BuildSalvage(go.transform, idx); break;
                    case "plane": BuildSeaplane(go.transform, idx); break;
                }

                // Tall translucent amber beacon column & point light so explorers can spot sites across the chart
                var beacon = new GameObject("Beacon");
                beacon.transform.SetParent(go.transform, false);
                beacon.transform.localPosition = new Vector3(0f, onLand ? 2f : 1.5f, 0f);
                beacon.AddComponent<MeshFilter>().sharedMesh = _beaconMesh;
                var bmr = beacon.AddComponent<MeshRenderer>();
                bmr.sharedMaterial = _beaconMat;
                bmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bmr.receiveShadows = false;
                site.Beacon = beacon;

                // small flag buoy / beacon lamp on water edge
                if (!onLand)
                {
                    var lampGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    lampGo.transform.SetParent(go.transform, false);
                    lampGo.transform.localPosition = new Vector3(0f, kind == "oilrig" ? 31f : 8.4f, 0f);
                    lampGo.transform.localScale = Vector3.one * (kind == "oilrig" ? 1.0f : 0.62f);
                    Destroy(lampGo.GetComponent<Collider>());
                    site.LampRenderer = lampGo.GetComponent<Renderer>();
                    site.LampMat = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.62f, 0.16f), 4.5f);
                    site.LampRenderer.sharedMaterial = site.LampMat;
                }
                site.Index = idx;
                if (PlayerPrefs.GetInt("expdisc_" + idx, 0) == 1)
                {
                    site.Discovered = true;
                    site.Progress = 1f;
                    DiscoveredCount++;
                    if (site.Beacon != null) site.Beacon.SetActive(false);
                }
                site.LastWorldPos = go.transform.position;
                Sites.Add(site);
                idx++;
            }
            _built = true;
        }

        public void Clear()
        {
            for (int i = 0; i < Sites.Count; i++)
                if (Sites[i].Root != null) Destroy(Sites[i].Root.gameObject);
            Sites.Clear();
            DiscoveredCount = 0;
            NearestSite = null;
            NearestDist = 99999f;
            _built = false;
        }

        // ----- World placement helpers -----
        private static Vector2 FindWater(float cx, float cz, float minDepth, float maxSearch)
        {
            if (ArchipelagoWorld.GetWaterDepth(cx, cz) >= minDepth) return new Vector2(cx, cz);
            for (float r = 12f; r <= maxSearch; r += 12f)
            {
                for (int k = 0; k < 12; k++)
                {
                    float a = k * 0.5236f;
                    float x = cx + Mathf.Cos(a) * r, z = cz + Mathf.Sin(a) * r;
                    if (ArchipelagoWorld.GetWaterDepth(x, z) >= minDepth) return new Vector2(x, z);
                }
            }
            return new Vector2(cx, cz);
        }

        private static Vector2 FindShore(float cx, float cz, float minH, float maxH)
        {
            float h = ArchipelagoWorld.GetTerrainHeight(cx, cz);
            if (h >= minH && h <= maxH) return new Vector2(cx, cz);
            // Spiral outwards; relax height window if needed
            for (float r = 10f; r <= 120f; r += 10f)
            {
                for (int k = 0; k < 16; k++)
                {
                    float a = k * 0.3927f;
                    float x = cx + Mathf.Cos(a) * r, z = cz + Mathf.Sin(a) * r;
                    float hh = ArchipelagoWorld.GetTerrainHeight(x, z);
                    if (hh >= minH && hh <= maxH) return new Vector2(x, z);
                }
            }
            return new Vector2(cx, cz);
        }

        // ----- Mesh helpers -----
        private static GameObject AddBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            go.AddComponent<MeshFilter>().sharedMesh = CubeMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            return go;
        }
        private static Mesh _cubeMesh;
        private static Mesh CubeMesh
        {
            get
            {
                if (_cubeMesh == null)
                {
                    var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    _cubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                    Destroy(tmp);
                }
                return _cubeMesh;
            }
        }

        private static GameObject AddCyl(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject AddRounded(string name, Transform parent, Vector3 pos, Vector3 size, float power, Material mat, Quaternion? rot = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            if (rot.HasValue) go.transform.localRotation = rot.Value;
            go.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateRoundedBoxMesh(size.x, size.y, size.z, power);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            return go;
        }

        private static GameObject AddTube(string name, Transform parent, Vector3 a, Vector3 b, float r, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            Vector3 d = b - a; float len = Mathf.Max(0.01f, d.magnitude);
            go.transform.localPosition = (a + b) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
            go.transform.localScale = new Vector3(r * 2f, len * 0.5f, r * 2f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static void AddLight(Transform parent, Vector3 pos, Color col, float range, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.range = range;
            l.intensity = intensity;
        }

        private static Mesh CreateBeaconMesh(float radius, float height)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int segs = 16;
            for (int y = 0; y <= 1; y++)
            {
                for (int i = 0; i <= segs; i++)
                {
                    float u = i / (float)segs, a = u * 6.2831853f;
                    verts.Add(new Vector3(Mathf.Cos(a) * radius, y * height, Mathf.Sin(a) * radius));
                    uvs.Add(new Vector2(u, y));
                }
            }
            int row = segs + 1;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i, i1 = i + 1, i2 = i + row, i3 = i2 + 1;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
            var m = new Mesh();
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0); m.RecalculateNormals();
            return m;
        }

        // ----- Site builders -----
        private void BuildWreck(Transform t, int idx)
        {
            float yaw = (idx * 47f) % 360f;
            var body = new GameObject("WreckBody");
            body.transform.SetParent(t, false);
            body.transform.localRotation = Quaternion.Euler((idx % 3 - 1) * 7f, yaw, (idx % 2 == 0 ? 14f : -12f));
            // Curved hull keel & ribs
            AddRounded("Keel", body.transform, new Vector3(0f, 0.5f, 0f), new Vector3(3.2f, 3.4f, 14f), 0.56f, _woodDark);
            for (int i = -4; i <= 4; i++)
            {
                float z = i * 1.45f;
                float w = 3.4f - Mathf.Abs(i) * 0.28f;
                // exposed hull ribs
                AddTube("RibL", body.transform, new Vector3(-w * 0.46f, 1.2f, z), new Vector3(-w * 0.56f, 4.3f - Mathf.Abs(i) * 0.22f, z), 0.13f, _woodDark);
                AddTube("RibR", body.transform, new Vector3(w * 0.46f, 1.2f, z), new Vector3(w * 0.56f, 4.3f - Mathf.Abs(i) * 0.22f, z), 0.13f, _woodDark);
                AddBox("Plank", body.transform, new Vector3(0f, 1.8f + (i % 2) * 0.2f, z + 0.15f), new Vector3(w * 0.9f, 0.16f, 1.2f), _wood, Quaternion.Euler(0f, (i * 5f) % 7f, 0f));
            }
            // Deckhouse & broken masts
            AddRounded("Cabin", body.transform, new Vector3(0f, 3.1f, -2.2f), new Vector3(2.6f, 2.0f, 3.4f), 0.5f, _wood);
            AddBox("CabinRoof", body.transform, new Vector3(0f, 4.2f, -2.2f), new Vector3(2.9f, 0.2f, 3.7f), _woodDark);
            AddCyl("MastMain", body.transform, new Vector3(0f, 6.4f, 1.0f), new Vector3(0.32f, 5.2f, 0.32f), _woodDark, Quaternion.Euler(12f, 0f, -9f));
            AddCyl("MastBroken", body.transform, new Vector3(0.3f, 5.3f, -3.4f), new Vector3(0.24f, 2.8f, 0.24f), _woodDark, Quaternion.Euler(-22f, 0f, 18f));
            AddBox("Yard", body.transform, new Vector3(-0.4f, 7.8f, 1.3f), new Vector3(4.4f, 0.16f, 0.16f), _woodDark, Quaternion.Euler(0f, 0f, 14f));
            AddCyl("Capstan", body.transform, new Vector3(0f, 3.4f, 4.2f), new Vector3(0.55f, 0.45f, 0.55f), _rust);
        }

        private void BuildOilRig(Transform t, int idx)
        {
            float yaw = idx * 23f;
            var body = new GameObject("RigBody");
            body.transform.SetParent(t, false);
            body.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float legOff = 9.5f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    AddTube("Leg", body.transform, new Vector3(sx * legOff, -9f, sz * legOff), new Vector3(sx * legOff, 13f, sz * legOff), 0.85f, _rust);
                    AddCyl("LegFoot", body.transform, new Vector3(sx * legOff, 0.4f, sz * legOff), new Vector3(2.4f, 0.9f, 2.4f), _black);
                }
            // Cross bracing
            for (int s = -1; s <= 1; s += 2)
            {
                AddTube("BraceX1", body.transform, new Vector3(-legOff, 12f, s * legOff), new Vector3(legOff, 8f, s * legOff), 0.24f, _steel);
                AddTube("BraceX2", body.transform, new Vector3(-legOff, 9f, s * legOff), new Vector3(legOff, 12.5f, s * legOff), 0.24f, _steel);
                AddTube("BraceZ1", body.transform, new Vector3(s * legOff, 12f, -legOff), new Vector3(s * legOff, 8.6f, legOff), 0.24f, _steel);
                AddTube("BraceZ2", body.transform, new Vector3(s * legOff, 8.6f, -legOff), new Vector3(s * legOff, 12f, legOff), 0.24f, _steel);
            }
            // Main deck platforms
            AddBox("MainDeck", body.transform, new Vector3(0f, 13.1f, 0f), new Vector3(23f, 0.7f, 23f), _rust);
            AddBox("DeckTrim", body.transform, new Vector3(0f, 13.55f, 0f), new Vector3(23.4f, 0.24f, 23.4f), _yellow);
            AddBox("SubDeck", body.transform, new Vector3(0f, 9.4f, 0f), new Vector3(14f, 0.4f, 14f), _steel);
            // Derrick tower (four tapered legs + X braces)
            float b = 4.6f, tp = 1.1f, h0 = 13.5f, h1 = 38f;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    AddTube("DerrickLeg", body.transform, new Vector3(sx * b, h0, sz * b), new Vector3(sx * tp, h1, sz * tp), 0.28f, _steel);
                }
            for (int lvl = 0; lvl < 4; lvl++)
            {
                float f0 = lvl / 4f, f1 = (lvl + 1) / 4f;
                float y0 = Mathf.Lerp(h0, h1, f0), y1 = Mathf.Lerp(h0, h1, f1);
                float r0 = Mathf.Lerp(b, tp, f0), r1 = Mathf.Lerp(b, tp, f1);
                AddBox("DerrickTier", body.transform, new Vector3(0f, y0, 0f), new Vector3(r0 * 2f, 0.28f, r0 * 2f), _steel);
                AddTube("DerrickX", body.transform, new Vector3(-r0, y0, -r0), new Vector3(r1, y1, -r1), 0.12f, _steel);
                AddTube("DerrickX", body.transform, new Vector3(r0, y0, -r0), new Vector3(-r1, y1, -r1), 0.12f, _steel);
                AddTube("DerrickX", body.transform, new Vector3(-r0, y0, r0), new Vector3(r1, y1, r1), 0.12f, _steel);
                AddTube("DerrickX", body.transform, new Vector3(r0, y0, r0), new Vector3(-r1, y1, r1), 0.12f, _steel);
            }
            AddBox("DerrickCrown", body.transform, new Vector3(0f, h1 + 0.2f, 0f), new Vector3(2.6f, 0.5f, 2.6f), _orange);
            // Flare boom with flame lamp
            AddTube("FlareBoom", body.transform, new Vector3(9f, 14f, 6f), new Vector3(22f, 24f, 14f), 0.42f, _rust);
            AddCyl("FlareTip", body.transform, new Vector3(22.3f, 24.8f, 14.2f), new Vector3(0.7f, 1.6f, 0.7f), _redLamp);
            AddLight(body.transform, new Vector3(22.3f, 25f, 14.2f), new Color(1f, 0.45f, 0.15f), 45f, 20f);
            // Living quarters block + helideck + crane
            AddRounded("Quarters", body.transform, new Vector3(-6.5f, 16.1f, -5.5f), new Vector3(8.5f, 5.4f, 9f), 0.34f, _white);
            for (int row = 0; row < 2; row++)
                for (int c = 0; c < 3; c++)
                    AddBox("RigWindow", body.transform, new Vector3(-2.2f, 15.5f + row * 2.2f, -8f + c * 2.6f), new Vector3(0.14f, 0.9f, 1.4f), _warmLamp);
            AddBox("HeliDeck", body.transform, new Vector3(-16f, 15.4f, 8f), new Vector3(10f, 0.4f, 10f), _steel);
            AddCyl("HeliCircle", body.transform, new Vector3(-16f, 15.65f, 8f), new Vector3(7.5f, 0.08f, 7.5f), _yellow);
            AddBox("CraneBase", body.transform, new Vector3(8f, 15.2f, -8f), new Vector3(2.6f, 2.8f, 2.6f), _orange);
            AddTube("CraneBoom", body.transform, new Vector3(8f, 16.5f, -8f), new Vector3(18f, 25f, -16f), 0.38f, _orange);
            AddTube("Cable", body.transform, new Vector3(18f, 25f, -16f), new Vector3(18f, 14f, -16f), 0.06f, _steel);
            AddCyl("Hook", body.transform, new Vector3(18f, 13.6f, -16f), new Vector3(0.7f, 0.7f, 0.7f), _rust);
            AddBox("StairTower", body.transform, new Vector3(11.2f, 21f, 11.2f), new Vector3(1.6f, 1.6f, 16f), _steel);
            // Master warning lamps
            AddCyl("RigBeacon", body.transform, new Vector3(0f, 39f, 0f), new Vector3(0.7f, 0.9f, 0.7f), _redLamp);
            AddLight(body.transform, new Vector3(0f, 39.5f, 0f), new Color(1f, 0.18f, 0.12f), 55f, 28f);
            // Solid collider so vessels collide with platform legs
            var rb = t.gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            var bc = t.gameObject.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 10f, 0f); bc.size = new Vector3(20f, 22f, 20f);
        }

        private void BuildRuin(Transform t, float terrainH, int idx)
        {
            // Circular stone watch-tower ruin with broken crown, arch doorway & scattered blocks
            var body = new GameObject("RuinBody");
            body.transform.SetParent(t, false);
            body.transform.localRotation = Quaternion.Euler(0f, idx * 51f, 0f);
            float r = 3.6f;
            int segs = 12;
            for (int i = 0; i < segs; i++)
            {
                float a = i / (float)segs * 6.2831853f;
                float cx = Mathf.Cos(a) * r, cz = Mathf.Sin(a) * r;
                // leave a doorway gap facing +Z
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, 90f)) < 22f) continue;
                float h = 4.6f + Mathf.Sin(i * 1.7f + idx) * 1.8f + (i % 3) * 0.5f;
                AddBox("WallSeg", body.transform, new Vector3(cx, h * 0.5f + 0.1f, cz), new Vector3(2.1f, h, 1.05f), _stone, Quaternion.Euler(0f, -(a * Mathf.Rad2Deg) + 90f, 0f));
                // crenellation blocks
                if (i % 2 == 0) AddBox("Merlon", body.transform, new Vector3(cx, h + 0.55f, cz), new Vector3(1.1f, 1.0f, 1.1f), _stone, Quaternion.Euler(0f, -(a * Mathf.Rad2Deg) + 90f, 0f));
            }
            // Inner collapsed floor slab & stone arch lintel
            AddCyl("FloorSlab", body.transform, new Vector3(0f, 0.35f, 0f), new Vector3(r * 2f, 0.35f, r * 2f), _stone);
            AddBox("DoorLintel", body.transform, new Vector3(0f, 3.9f, r - 0.2f), new Vector3(2.9f, 0.7f, 1.4f), _stone);
            AddBox("Altar", body.transform, new Vector3(0f, 1.0f, 0f), new Vector3(1.8f, 0.9f, 1.8f), _stone, Quaternion.Euler(0f, 20f, 0f));
            // Fallen rubble blocks
            for (int k = 0; k < 7; k++)
            {
                float a = k * 0.9f + idx;
                float rr = 5.2f + (k % 3) * 1.1f;
                AddBox("Rubble", body.transform, new Vector3(Mathf.Cos(a) * rr, 0.45f, Mathf.Sin(a) * rr), new Vector3(1.2f + (k % 3) * 0.4f, 0.8f, 1.0f), _stone, Quaternion.Euler(k * 13f, k * 37f, k * 9f));
            }
            // warm lantern on a pole at entrance
            AddCyl("LanternPole", body.transform, new Vector3(0f, 2.3f, r + 2.2f), new Vector3(0.16f, 2.2f, 0.16f), _woodDark);
            AddCyl("Lantern", body.transform, new Vector3(0f, 4.7f, r + 2.2f), new Vector3(0.42f, 0.42f, 0.42f), _warmLamp);
            AddLight(body.transform, new Vector3(0f, 4.7f, r + 2.2f), new Color(1f, 0.72f, 0.35f), 22f, 12f);
        }

        private void BuildShack(Transform t, int idx)
        {
            var body = new GameObject("ShackBody");
            body.transform.SetParent(t, false);
            body.transform.localRotation = Quaternion.Euler(0f, idx * 61f, 0f);
            float deckH = 2.6f;
            // stilts
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    AddTube("Pile", body.transform, new Vector3(sx * 2.5f, -4.5f, sz * 2.2f), new Vector3(sx * 2.5f, deckH, sz * 2.2f), 0.22f, _woodDark);
            AddBox("Deck", body.transform, new Vector3(0f, deckH, 0f), new Vector3(6.4f, 0.26f, 5.8f), _wood);
            AddRounded("Cabin", body.transform, new Vector3(0f, deckH + 1.55f, -0.4f), new Vector3(4.4f, 2.8f, 3.8f), 0.16f, idx % 2 == 0 ? _orange : _wood);
            AddBox("Roof", body.transform, new Vector3(0f, deckH + 3.05f, -0.4f), new Vector3(5.1f, 0.28f, 4.6f), _rust, Quaternion.Euler(0f, 0f, 5f));
            AddBox("Window", body.transform, new Vector3(2.22f, deckH + 1.85f, 0.0f), new Vector3(0.12f, 0.95f, 1.35f), _warmLamp);
            AddBox("WindowFront", body.transform, new Vector3(0f, deckH + 1.85f, 1.52f), new Vector3(1.4f, 0.9f, 0.12f), _warmLamp);
            AddBox("Door", body.transform, new Vector3(-1.2f, deckH + 1.25f, 1.52f), new Vector3(0.9f, 1.9f, 0.12f), _woodDark);
            // net drying rack + ladder + mooring posts
            for (int s = -1; s <= 1; s += 2) AddTube("RackPost", body.transform, new Vector3(s * 3.3f, deckH, 2.4f), new Vector3(s * 3.3f, deckH + 2.3f, 2.4f), 0.09f, _woodDark);
            AddTube("RackBar", body.transform, new Vector3(-3.3f, deckH + 2.3f, 2.4f), new Vector3(3.3f, deckH + 2.3f, 2.4f), 0.08f, _woodDark);
            AddBox("FishingNet", body.transform, new Vector3(0f, deckH + 1.35f, 2.55f), new Vector3(5.9f, 1.75f, 0.08f), _black);
            AddLight(body.transform, new Vector3(1.6f, deckH + 2.7f, 1.8f), new Color(1f, 0.74f, 0.38f), 24f, 16f);
            AddTube("MooringPost", body.transform, new Vector3(3.7f, -1.5f, 2.0f), new Vector3(3.7f, deckH + 0.9f, 2.0f), 0.18f, _woodDark);
        }

        private void BuildResearchBuoy(Transform t, int idx)
        {
            // Large yellow oceanographic buoy with tower, solar panel, dish & instruments
            AddCyl("FloatBase", t, new Vector3(0f, 0.5f, 0f), new Vector3(4.4f, 0.9f, 4.4f), _yellow);
            AddCyl("FloatBand", t, new Vector3(0f, 1.35f, 0f), new Vector3(4.0f, 0.25f, 4.0f), _black);
            AddCyl("FloatTop", t, new Vector3(0f, 1.9f, 0f), new Vector3(2.4f, 0.5f, 2.4f), _orange);
            AddTube("Mast", t, new Vector3(0f, 2.1f, 0f), new Vector3(0f, 7.6f, 0f), 0.16f, _steel);
            AddBox("SolarPanel", t, new Vector3(1.5f, 4.6f, 0f), new Vector3(2.6f, 0.12f, 1.7f), _black, Quaternion.Euler(0f, 0f, -26f));
            AddCyl("Dish", t, new Vector3(-1.3f, 5.6f, 0.2f), new Vector3(1.5f, 0.28f, 1.5f), _white, Quaternion.Euler(18f, 0f, 62f));
            AddCyl("SensorArm", t, new Vector3(0f, 6.6f, 0f), new Vector3(0.9f, 0.12f, 0.9f), _white);
            AddBox("Instrument", t, new Vector3(0.85f, 6.25f, 0f), new Vector3(0.7f, 0.5f, 0.7f), _steel);
            AddCyl("LampTop", t, new Vector3(0f, 8.1f, 0f), new Vector3(0.5f, 0.55f, 0.5f), _greenLamp);
            AddLight(t, new Vector3(0f, 8.2f, 0f), new Color(0.4f, 1f, 0.6f), 24f, 14f);
        }

        private void BuildSalvage(Transform t, int idx)
        {
            // Floating cluster of orange emergency salvage crates with a strobe buoy
            var crates = new GameObject("Crates");
            crates.transform.SetParent(t, false);
            crates.transform.localRotation = Quaternion.Euler(0f, idx * 37f, 0f);
            AddRounded("CrateA", crates.transform, new Vector3(0f, 0.55f, 0f), new Vector3(2.6f, 1.3f, 1.9f), 0.18f, _orange);
            AddRounded("CrateB", crates.transform, new Vector3(2.2f, 0.35f, 1.2f), new Vector3(1.5f, 1.0f, 1.2f), 0.20f, _yellow, Quaternion.Euler(0f, 24f, 6f));
            AddRounded("CrateC", crates.transform, new Vector3(-1.7f, 0.30f, -1.1f), new Vector3(1.2f, 0.85f, 1.0f), 0.20f, _white, Quaternion.Euler(0f, -19f, -5f));
            AddBox("StrapA", crates.transform, new Vector3(0f, 0.57f, 0f), new Vector3(2.68f, 1.36f, 0.20f), _black);
            AddBox("StrapB", crates.transform, new Vector3(0f, 0.57f, 0f), new Vector3(0.24f, 1.36f, 1.96f), _black);
            AddTube("MarkerPole", crates.transform, new Vector3(0f, 1.1f, 0f), new Vector3(0f, 3.2f, 0f), 0.06f, _steel);
            AddCyl("MarkerLamp", crates.transform, new Vector3(0f, 3.35f, 0f), new Vector3(0.38f, 0.34f, 0.38f), _redLamp);
            AddLight(crates.transform, new Vector3(0f, 3.4f, 0f), new Color(1f, 0.45f, 0.2f), 20f, 12f);
        }

        private void BuildSeaplane(Transform t, int idx)
        {
            var body = new GameObject("PlaneBody");
            body.transform.SetParent(t, false);
            body.transform.localRotation = Quaternion.Euler(4f, idx * 73f, idx % 2 == 0 ? 16f : -13f);
            AddRounded("Fuselage", body.transform, new Vector3(0f, 1.4f, 0f), new Vector3(1.8f, 1.9f, 9.2f), 0.58f, _white);
            AddRounded("Cockpit", body.transform, new Vector3(0f, 2.2f, 1.6f), new Vector3(1.35f, 0.9f, 2.0f), 0.62f, _black);
            AddRounded("Nose", body.transform, new Vector3(0f, 1.3f, 4.9f), new Vector3(1.4f, 1.4f, 1.6f), 0.75f, _orange);
            // Low wings
            AddRounded("WingL", body.transform, new Vector3(-4.6f, 2.3f, 0.4f), new Vector3(8.2f, 0.34f, 2.1f), 0.5f, _white, Quaternion.Euler(0f, 0f, 6f));
            AddRounded("WingR", body.transform, new Vector3(4.4f, 1.9f, 0.2f), new Vector3(7.6f, 0.34f, 2.0f), 0.5f, _white, Quaternion.Euler(0f, 0f, -12f));
            AddRounded("TailFin", body.transform, new Vector3(0f, 3.0f, -4.1f), new Vector3(0.32f, 2.2f, 2.0f), 0.4f, _orange);
            AddRounded("TailWing", body.transform, new Vector3(0f, 2.2f, -4.2f), new Vector3(3.6f, 0.26f, 1.1f), 0.5f, _white);
            AddCyl("FloatL", body.transform, new Vector3(-1.6f, 0.15f, 0.4f), new Vector3(0.52f, 2.2f, 0.52f), _steel, Quaternion.Euler(90f, 0f, 0f));
            AddCyl("FloatR", body.transform, new Vector3(1.6f, 0.15f, 0.4f), new Vector3(0.52f, 2.2f, 0.52f), _steel, Quaternion.Euler(90f, 0f, 0f));
            AddCyl("Prop", body.transform, new Vector3(0f, 1.5f, 5.65f), new Vector3(0.22f, 1.9f, 0.22f), _black, Quaternion.Euler(0f, 0f, 90f));
        }

        // ----- Runtime updates -----
        public void Tick(float time, float dt, WeatherPreset preset, Vector3 boatPos, MaritimeAudio audio, MissionManager mm)
        {
            if (!_built) return;
            Vector3 bp = boatPos; bp.y = 0f;
            float nearestD = 99999f;
            ExplorationSite nearest = null;

            bool playing = mm == null || mm.Phase == GamePhase.Playing;
            // Lazy activation: distant sites (and their many renderers/lights) are switched off until the vessel approaches
            float lazyRange = (ArchipelagoWorld.CullScale * 720f) + 180f;
            float lazySq = lazyRange * lazyRange;
            for (int i = 0; i < Sites.Count; i++)
            {
                var s = Sites[i];
                if (s.Root == null) continue;
                float ddx = s.Pos.x - bp.x, ddz = s.Pos.y - bp.z;
                bool near = ShowcaseAll || (ddx * ddx + ddz * ddz) <= lazySq;
                if (s.Root.gameObject.activeSelf != near) s.Root.gameObject.SetActive(near);
                if (!near) continue;
                if (s.BobAmp > 0.01f)
                {
                    float depth = ArchipelagoWorld.GetWaterDepth(s.Pos.x, s.Pos.y);
                    OceanMath.SampleWave(s.Pos.x, s.Pos.y, time, preset.WaveScale, preset.WaveSpeedScale, depth, out float wy, out Vector3 wn);
                    s.Root.position = new Vector3(s.Pos.x, wy * s.BobAmp + (s.Kind == "oilrig" ? 2.0f : 0f), s.Pos.y);
                    s.Root.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, wn, s.Kind == "oilrig" ? 0.25f : 0.62f));
                }
                // Lamp blink animation
                if (s.LampRenderer != null)
                {
                    bool on = Mathf.Sin(time * (s.Kind == "oilrig" ? 2.2f : 3.1f) + s.Phase) > 0.15f;
                    s.LampRenderer.enabled = on;
                }
                s.LastWorldPos = s.Root.position;

                if (s.Discovered || !playing) continue;
                float d = Vector2.Distance(new Vector2(bp.x, bp.z), s.Pos);
                if (d < nearestD) { nearestD = d; nearest = s; }
                if (d < s.Radius)
                {
                    s.Progress = Mathf.Min(1f, s.Progress + dt * 1.15f);
                    if (s.Progress >= 1f)
                    {
                        s.Discovered = true;
                        DiscoveredCount++;
                        PlayerPrefs.SetInt("expdisc_" + s.Index, 1);
                        PlayerPrefs.Save();
                        if (s.Beacon != null) s.Beacon.SetActive(false);
                        if (audio != null) audio.PlayRescueSuccess();
                        if (mm != null)
                        {
                            mm.ShowRadio($"★ 發現探索點（{DiscoveredCount}/{Total}）：{s.Name} — {s.Desc}", 6.8f);
                            if (DiscoveredCount >= Total) mm.CompleteExploration();
                        }
                    }
                }
                else
                {
                    s.Progress = Mathf.Max(0f, s.Progress - dt * 0.6f);
                }
            }
            NearestSite = nearest;
            NearestDist = nearestD;
        }
    }
}
