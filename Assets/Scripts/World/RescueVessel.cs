using System.Collections.Generic;
using Stormwatch.Core;
using Stormwatch.Graphics;
using UnityEngine;

namespace Stormwatch.World
{
    /// <summary>
    /// High-craft Coast Guard SAR Cutter ("104 破浪號"):
    /// - Watertight curved flared V-hull with bespoke 2048px weathered marine paint PBR maps (panels, rivets,
    ///   reflective band, hull lettering, boot top, antifouling, salt streaks), contoured anti-slip deck,
    ///   continuous rubber D-fender AND a full inflatable Hypalon RIB collar around the gunwale
    /// - Detailed wheelhouse: navy base stripe, orange visor roof, reverse-raked glazed windshield + mullions & wipers,
    ///   rubber gaskets, side sliding door, portholes, SAR 104 decals, roof grab rails, horn, hatch, hollow torus lifebuoys
    /// - Swept radar mast, rotating radar bar, dual SATCOM radomes, liferaft canisters, swept exhaust stacks, VHF whips
    /// - Aft A-frame gantry + hydraulic ram + winch drum + coiled hawser, deck rescue cases, hanging fenders,
    ///   stern swim platform + boarding ladder, twin waterjet nozzles, bow guardrails, anchor roller, deck hatch
    /// - Halogen searchlight pedestal turret, twin bow/stern wake emitters, navigation lights & amber strobe
    /// All structural materials use uniform physical texel-density triplanar PBR (no stretched UVs).
    /// </summary>
    public class RescueVessel : MonoBehaviour
    {
        public bool SearchlightOn = true;
        public float SearchlightYawDeg = 0f;
        public Transform SearchlightPivot { get; private set; }
        public Transform BridgeEye { get; private set; }
        public Vector3 SpotWorldPos => SearchlightPivot != null ? SearchlightPivot.position : transform.position + Vector3.up * 4f;
        public Vector3 SpotWorldDir => SearchlightPivot != null ? SearchlightPivot.forward : transform.forward;
        public float SpotShaderIntensity { get; private set; }

        private Transform _radarBar;
        private Transform _anemometer;
        private Light _spotLight;
        private Material _beamMat;
        private GameObject _beamMeshGo;
        private Light _strobeLight;
        private Renderer _strobeMesh;
        private ParticleSystem _bowSprayPS;
        private ParticleSystem _wakePS;
        private ParticleSystem.EmissionModule _bowEmit;
        private ParticleSystem.EmissionModule _wakeEmit;
        private TrailRenderer _wakeTrailL;
        private TrailRenderer _wakeTrailR;

        public static Mesh SharedTorusLifebuoy { get; private set; }
        private static bool _sharedBuilt;

        public void BuildVessel()
        {
            ProceduralTextures.EnsureGenerated();
            if (!_sharedBuilt)
            {
                SharedTorusLifebuoy = ProceduralMeshes.CreateTorus(0.34f, 0.095f, 22, 9);
                _sharedBuilt = true;
            }

            // ----- Bespoke hull PBR maps (2048x1024 painted marine aluminium panels, seams, rivets, livery) -----
            var hullMat = TextureBank.MakePBR("vessel_hull_104", "rescue_hull", Color.white, new Vector2(1.0f, 1.0f),
                normalScale: 1.35f, metalScale: 1.0f, smoothScale: 1.0f, smoothBias: 0.0f, aoStrength: 1.0f, rimStrength: 0.28f);
            // Deck: painted non-slip steel via object-space triplanar concrete micro-relief (1.1m physical tile)
            var deckMat = TextureBank.MakeTriplanarObject("vessel_deck", "concrete", new Color(0.40f, 0.45f, 0.42f, 1f), 1.15f, 1.35f, 0f, 0.70f, 0.02f, 1.0f, 0.25f, true);

            // ----- Object-space triplanar PBR superstructure, rubber & stainless steel (fixed physical density) -----
            var cabinMat = TextureBank.MakeTriplanarObject("vessel_cabin", "metal_plate", new Color(0.93f, 0.94f, 0.96f, 1f), 1.05f, 0.85f, 0.10f, 0.88f, 0.06f, 1.0f, 0.35f, true);
            var navyMat = TextureBank.MakeTriplanarObject("vessel_navy", "metal_plate", new Color(0.075f, 0.19f, 0.38f, 1f), 1.00f, 0.85f, 0.10f, 0.88f, 0.05f, 1.0f, 0.32f, true);
            var rubberMat = TextureBank.MakeTriplanarObject("vessel_rubber", "rubber", new Color(0.115f, 0.125f, 0.145f, 1f), 1.65f, 1.45f, 0f, 0.55f, 0.0f, 1.0f, 0.25f, true);
            var steelMat = TextureBank.MakeTriplanarObject("vessel_steel", "metal_plate", new Color(0.82f, 0.86f, 0.90f, 1f), 1.20f, 0.95f, 1.0f, 0.95f, 0.05f, 1.0f, 0.40f, true);
            var darkFrameMat = TextureBank.MakeTriplanarObject("vessel_darkframe", "metal_plate", new Color(0.115f, 0.135f, 0.165f, 1f), 1.10f, 0.95f, 0.70f, 0.92f, 0.04f, 1.0f, 0.32f, true);
            var orangeMat = TextureBank.MakeTriplanarObject("vessel_orange", "metal_plate", new Color(0.94f, 0.30f, 0.08f, 1f), 1.05f, 0.95f, 0.20f, 0.90f, 0.05f, 1.0f, 0.32f, true);
            var glassMat = ProceduralTextures.MakeLitMaterial(new Color(0.03f, 0.075f, 0.125f), 0.97f, 0.88f);
            var whiteMat = TextureBank.MakeTriplanarObject("vessel_white", "metal_plate", new Color(0.94f, 0.95f, 0.96f, 1f), 1.10f, 0.88f, 0.15f, 0.88f, 0.05f, 1.0f, 0.32f, true);
            var yellowMat = TextureBank.MakeTriplanarObject("vessel_yellow", "metal_plate", new Color(0.94f, 0.72f, 0.10f, 1f), 1.10f, 0.95f, 0.20f, 0.88f, 0.05f, 1.0f, 0.30f, true);
            var ropeMat = ProceduralTextures.MakeLitMaterial(new Color(0.84f, 0.72f, 0.48f), 0.92f, 0f);
            var helmGlowMat = ProceduralTextures.MakeEmissive(new Color(0.32f, 0.85f, 0.72f), 1.2f);
            // Real CC0 teak decking & cream marine leather upholstery (triplanar object frame, real albedo)
            var teakMat = TextureBank.MakeTriplanarObject("vessel_teak", "teak", Color.white, 1.35f, 1.15f, 0f, 0.74f, 0.03f, 1.0f, 0.22f, false, true);
            var leatherMat = TextureBank.MakeTriplanarObject("vessel_leather", "leather", new Color(0.96f, 0.93f, 0.88f, 1f), 1.6f, 1.05f, 0f, 0.62f, 0.03f, 1.0f, 0.12f, false, true);
            var brassMat = TextureBank.MakeTriplanarObject("vessel_brass", "metal_plate", new Color(0.72f, 0.56f, 0.25f, 1f), 2.2f, 0.85f, 0.95f, 0.86f, 0.04f, 1.0f, 0.32f, true);

            // 1. Watertight curved flared V-Hull + contoured deck + continuous D-fender + inflatable RIB collar
            var hullGo = new GameObject("SculptedVHull");
            hullGo.transform.SetParent(transform, false);
            hullGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateRescueOuterHull();
            var hmr = hullGo.AddComponent<MeshRenderer>();
            hmr.sharedMaterial = hullMat;
            hmr.castShadows = true;
            hmr.receiveShadows = true;

            var deckGo = new GameObject("ContouredDeck");
            deckGo.transform.SetParent(transform, false);
            deckGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateRescueDeckMesh();
            var dmr = deckGo.AddComponent<MeshRenderer>();
            dmr.sharedMaterial = deckMat;
            dmr.castShadows = true;
            dmr.receiveShadows = true;

            var fenderGo = new GameObject("ContinuousRubberFender");
            fenderGo.transform.SetParent(transform, false);
            fenderGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateRubberFenderMesh();
            var fmr = fenderGo.AddComponent<MeshRenderer>();
            fmr.sharedMaterial = rubberMat;
            fmr.castShadows = true;
            fmr.receiveShadows = true;

            var chineGo = new GameObject("ChineSprayRail");
            chineGo.transform.SetParent(transform, false);
            chineGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateChineSprayRailMesh();
            var chmr = chineGo.AddComponent<MeshRenderer>();
            chmr.sharedMaterial = rubberMat;
            chmr.castShadows = true;
            chmr.receiveShadows = true;

            var collarGo = new GameObject("InflatableRIBCollar");
            collarGo.transform.SetParent(transform, false);
            collarGo.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateRibCollarMesh();
            var cmr = collarGo.AddComponent<MeshRenderer>();
            cmr.sharedMaterial = rubberMat;
            cmr.castShadows = true;
            cmr.receiveShadows = true;

            // Aft swim platform (teak inlay) & twin waterjet nozzles + jet grilles
            CreateBox("SternSwimStep", transform, new Vector3(0f, 0.68f, -7.18f), new Vector3(3.6f, 0.22f, 0.92f), navyMat);
            CreateRounded("SwimStepTeak", transform, new Vector3(0f, 0.805f, -7.18f), new Vector3(3.42f, 0.06f, 0.86f), 0.16f, teakMat);
            CreateBox("SwimStepRubRail", transform, new Vector3(0f, 0.80f, -7.62f), new Vector3(3.65f, 0.09f, 0.08f), rubberMat);
            // Teak laid cockpit sole inlay (aft deck) & sliding hatch rail
            CreateRounded("CockpitTeakSole", transform, new Vector3(0f, 1.575f, -4.72f), new Vector3(2.72f, 0.06f, 2.15f), 0.14f, teakMat);
            CreateBox("CockpitSoleBorder", transform, new Vector3(0f, 1.548f, -4.72f), new Vector3(2.84f, 0.035f, 2.27f), darkFrameMat);
            for (int s = -1; s <= 1; s += 2)
            {
                var jet = CreateCyl("Waterjet", transform, new Vector3(s * 0.94f, 0.26f, -6.95f), new Vector3(0.54f, 0.62f, 0.54f), darkFrameMat);
                jet.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var nozzleRing = CreateCyl("WaterjetNozzle", transform, new Vector3(s * 0.94f, 0.30f, -7.2f), new Vector3(0.42f, 0.16f, 0.42f), steelMat);
                nozzleRing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            // 2. Sculpted Wheelhouse Superstructure — rounded superellipsoid shell & domed roof (no square boxiness!)
            CreateRounded("CabinLower", transform, new Vector3(0f, 2.24f, -0.5f), new Vector3(3.58f, 1.52f, 5.86f), 0.32f, cabinMat);
            CreateRounded("CabinNavyBase", transform, new Vector3(0f, 1.60f, -0.5f), new Vector3(3.66f, 0.28f, 5.98f), 0.34f, navyMat);
            CreateRounded("CabinUpper", transform, new Vector3(0f, 3.44f, -0.78f), new Vector3(3.36f, 1.36f, 4.58f), 0.38f, cabinMat);
            // Rubber coaming / gasket trim strips (rounded) at waist & roof edge
            CreateRounded("CabinWaistTrim", transform, new Vector3(0f, 2.99f, -0.68f), new Vector3(3.64f, 0.12f, 5.56f), 0.34f, darkFrameMat);
            CreateRounded("CabinAftTrim", transform, new Vector3(0f, 2.30f, -3.44f), new Vector3(3.48f, 0.13f, 0.14f), 0.40f, darkFrameMat);
            // Domed, smoothly contoured rescue-orange visor roof (superellipsoid double-bubble shell)
            CreateRounded("CabinRoof", transform, new Vector3(0f, 4.19f, -0.62f), new Vector3(3.94f, 0.46f, 5.86f), 0.56f, orangeMat);
            CreateRounded("CabinRoofCrown", transform, new Vector3(0f, 4.31f, -0.72f), new Vector3(3.18f, 0.30f, 5.05f), 0.72f, orangeMat);
            var brow = CreateRounded("RoofVisorBrow", transform, new Vector3(0f, 4.09f, 2.22f), new Vector3(3.40f, 0.20f, 0.66f), 0.66f, orangeMat);
            brow.transform.localRotation = Quaternion.Euler(15f, 0f, 0f);

            // Cabin corner grab bars & vertical edge trim
            for (int side = -1; side <= 1; side += 2)
            {
                CreateBox("CabinCornerTrimF" + side, transform, new Vector3(side * 1.64f, 3.42f, 1.42f), new Vector3(0.08f, 1.22f, 0.10f), darkFrameMat);
                CreateTube("AftGrabRail" + side, transform, new Vector3(side * 1.56f, 1.95f, -3.48f), new Vector3(side * 1.56f, 3.10f, -3.48f), 0.030f, steelMat);
            }

            // Aft weather door + porthole + framing
            CreateBox("AftDoorFrame", transform, new Vector3(0.62f, 2.48f, -3.41f), new Vector3(1.08f, 1.98f, 0.07f), darkFrameMat);
            CreateBox("AftDoor", transform, new Vector3(0.62f, 2.48f, -3.44f), new Vector3(0.95f, 1.85f, 0.10f), navyMat);
            CreateBox("AftDoorWin", transform, new Vector3(0.62f, 2.95f, -3.48f), new Vector3(0.55f, 0.48f, 0.08f), glassMat);
            CreateBox("AftDoorHandle", transform, new Vector3(1.02f, 2.42f, -3.50f), new Vector3(0.05f, 0.26f, 0.06f), steelMat);
            CreateBox("AftPorthole", transform, new Vector3(-0.45f, 3.50f, -3.03f), new Vector3(1.65f, 0.55f, 0.12f), glassMat);
            CreateBox("AftPortholeFrame", transform, new Vector3(-0.45f, 3.50f, -3.01f), new Vector3(1.80f, 0.68f, 0.08f), darkFrameMat);

            // Reverse-raked panoramic bridge windshield + mullions + wipers + rubber gasket frame
            CreateBox("WindshieldFrame", transform, new Vector3(0f, 3.44f, 1.47f), new Vector3(3.16f, 1.06f, 0.10f), darkFrameMat);
            var frontWin = CreateBox("Windshield", transform, new Vector3(0f, 3.44f, 1.52f), new Vector3(2.96f, 0.90f, 0.10f), glassMat);
            frontWin.transform.localRotation = Quaternion.Euler(11.5f, 0f, 0f);
            for (int m = -1; m <= 1; m++)
            {
                var mull = CreateBox("WinMullionF" + m, transform, new Vector3(m * 0.78f, 3.44f, 1.55f), new Vector3(0.085f, 0.96f, 0.16f), darkFrameMat);
                mull.transform.localRotation = Quaternion.Euler(11.5f, 0f, 0f);
            }
            for (int m = -1; m <= 1; m += 2)
            {
                var wiper = CreateBox("Wiper" + m, transform, new Vector3(m * 0.39f, 3.28f, 1.62f), new Vector3(0.028f, 0.52f, 0.035f), darkFrameMat);
                wiper.transform.localRotation = Quaternion.Euler(11.5f, 0f, 12f * m);
                var wiperPivot = CreateCyl("WiperMotor" + m, transform, new Vector3(m * 0.39f, 3.06f, 1.66f), new Vector3(0.07f, 0.06f, 0.07f), darkFrameMat);
                wiperPivot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            // Side bridge windows + mullions + rubber frames + starboard sliding door
            for (int side = -1; side <= 1; side += 2)
            {
                CreateBox("SideWinFrame" + side, transform, new Vector3(side * 1.62f, 3.46f, -0.58f), new Vector3(0.08f, 0.94f, 3.72f), darkFrameMat);
                CreateBox("SideWin" + side, transform, new Vector3(side * 1.65f, 3.46f, -0.58f), new Vector3(0.08f, 0.78f, 3.5f), glassMat);
                for (float wz = -1.6f; wz <= 0.6f; wz += 1.1f)
                    CreateBox("SideMullion", transform, new Vector3(side * 1.67f, 3.46f, wz), new Vector3(0.11f, 0.84f, 0.085f), darkFrameMat);
            }
            CreateBox("StarboardSideDoor", transform, new Vector3(1.77f, 2.08f, 0.55f), new Vector3(0.06f, 1.15f, 0.82f), navyMat);
            CreateBox("StarboardDoorWin", transform, new Vector3(1.80f, 2.38f, 0.55f), new Vector3(0.05f, 0.44f, 0.55f), glassMat);
            CreateBox("StarboardDoorHandle", transform, new Vector3(1.82f, 2.05f, 0.24f), new Vector3(0.05f, 0.20f, 0.05f), steelMat);
            CreateBox("HelmConsoleGlow", transform, new Vector3(0f, 2.86f, 0.78f), new Vector3(2.15f, 0.14f, 0.36f), helmGlowMat);

            // Bridge camera anchor just ahead of windshield
            var bridgeEyeGo = new GameObject("BridgeEye");
            bridgeEyeGo.transform.SetParent(transform, false);
            bridgeEyeGo.transform.localPosition = new Vector3(0f, 3.62f, 2.18f);
            BridgeEye = bridgeEyeGo.transform;

            // SAR 104 Cabin Decals (high-res Pillow raster plate)
            var decalTex = TextureBank.LoadTex("Textures/decals/rescue_decal");
            var decalMat = ProceduralTextures.MakeLitMaterial(Color.white, 0.62f, 0.10f, decalTex != null ? decalTex : ProceduralTextures.RescueDecal);
            CreateBox("DecalL", transform, new Vector3(-1.80f, 2.40f, -0.05f), new Vector3(0.035f, 0.64f, 3.05f), decalMat);
            CreateBox("DecalR", transform, new Vector3(1.80f, 2.40f, -0.05f), new Vector3(0.035f, 0.64f, 3.05f), decalMat);

            // 3. Roof Electronics, Rails, Horn, Hatch: swept mast, rotating radar bar, SATCOM radomes, liferaft canisters, exhausts, VHF whips
            var mast = CreateBox("SweptRadarMast", transform, new Vector3(0f, 5.15f, -1.65f), new Vector3(0.42f, 2.35f, 0.62f), cabinMat);
            mast.transform.localRotation = Quaternion.Euler(-12.5f, 0f, 0f);
            CreateBox("RadarMastYard", transform, new Vector3(0f, 5.65f, -1.45f), new Vector3(2.25f, 0.13f, 0.30f), steelMat);
            var radar = CreateBox("RadarBar", transform, new Vector3(0f, 5.98f, -1.45f), new Vector3(1.80f, 0.16f, 0.28f), whiteMat);
            _radarBar = radar.transform;
            CreateTube("RadarPedestal", transform, new Vector3(0f, 5.70f, -1.45f), new Vector3(0f, 5.92f, -1.45f), 0.07f, darkFrameMat);
            // Crossed secondary antenna yard + 4 VHF whips + GPS mushrooms
            for (int s = -1; s <= 1; s += 2)
            {
                var dome = CreateCyl("SatcomRadome", transform, new Vector3(s * 0.92f, 4.74f, -1.95f), new Vector3(0.58f, 0.48f, 0.58f), whiteMat);
                _ = dome;
                CreateBox("SatcomCradle" + s, transform, new Vector3(s * 0.92f, 4.50f, -1.95f), new Vector3(0.52f, 0.10f, 0.52f), darkFrameMat);
                var can = CreateCyl("LiferaftPod", transform, new Vector3(s * 1.12f, 4.72f, -0.35f), new Vector3(0.54f, 1.05f, 0.54f), whiteMat);
                can.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                CreateBox("LiferaftCradle" + s, transform, new Vector3(s * 1.06f, 4.50f, -0.35f), new Vector3(0.50f, 0.10f, 1.05f), darkFrameMat);
                CreateBox("LiferaftBand" + s, transform, new Vector3(s * 1.12f, 4.74f, -0.35f), new Vector3(0.57f, 0.09f, 0.57f), darkFrameMat);
                var ex = CreateCyl("Exhaust" + s, transform, new Vector3(s * 1.02f, 4.58f, -2.85f), new Vector3(0.24f, 1.45f, 0.24f), steelMat);
                ex.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
                CreateCyl("ExhaustTip" + s, transform, new Vector3(s * 1.02f, 5.26f, -2.97f), new Vector3(0.27f, 0.16f, 0.27f), darkFrameMat);
                var ant = CreateCyl("VhfWhip" + s, transform, new Vector3(s * 1.18f, 6.25f, -2.15f), new Vector3(0.035f, 4.4f, 0.035f), steelMat);
                ant.transform.localRotation = Quaternion.Euler(-7f, 0f, 0f);
                var whip2 = CreateCyl("VhfWhipAft" + s, transform, new Vector3(s * 1.25f, 5.6f, -3.0f), new Vector3(0.03f, 3.0f, 0.03f), steelMat);
                whip2.transform.localRotation = Quaternion.Euler(-5f, 0f, s * 5f);
            }
            // Twin chrome air horns on roof front (raised onto domed roof)
            for (int s = -1; s <= 1; s += 2)
            {
                var horn = CreateCyl("AirHorn" + s, transform, new Vector3(s * 0.44f, 4.48f, 1.58f), new Vector3(0.12f, 0.34f, 0.12f), steelMat);
                horn.transform.localRotation = Quaternion.Euler(78f, s * 8f, 0f);
                var hornBell = CreateCyl("AirHornBell" + s, transform, new Vector3(s * 0.44f, 4.44f, 1.86f), new Vector3(0.20f, 0.10f, 0.20f), steelMat);
                hornBell.transform.localRotation = Quaternion.Euler(78f, s * 8f, 0f);
            }
            CreateBox("RoofHatch", transform, new Vector3(-0.52f, 4.47f, -0.25f), new Vector3(0.92f, 0.08f, 0.92f), navyMat);
            CreateBox("RoofHatchRim", transform, new Vector3(-0.52f, 4.43f, -0.25f), new Vector3(1.04f, 0.05f, 1.04f), darkFrameMat);
            CreateCyl("GpsDome", transform, new Vector3(0.55f, 4.48f, -0.2f), new Vector3(0.24f, 0.10f, 0.24f), whiteMat);

            // Roof stainless grab rails (both sides + front crossbar) following the rounded roof line
            for (int s = -1; s <= 1; s += 2)
            {
                float rx = s * 1.58f;
                CreateTube("RoofRailSide" + s, transform, new Vector3(rx, 4.58f, -3.0f), new Vector3(rx, 4.58f, 1.55f), 0.032f, steelMat);
                foreach (float rz in new[] { -2.85f, -1.45f, 0.05f, 1.45f })
                    CreateTube("RoofRailPost", transform, new Vector3(rx, 4.28f, rz), new Vector3(rx, 4.58f, rz), 0.026f, steelMat);
            }
            CreateTube("RoofRailFront", transform, new Vector3(-1.58f, 4.58f, 1.55f), new Vector3(1.58f, 4.58f, 1.55f), 0.032f, steelMat);

            // Swept radar arch braces, anemometer, aft deck floodlights & brass portholes
            for (int s = -1; s <= 1; s += 2)
            {
                var archPts = new List<Vector3> { new Vector3(s * 1.34f, 4.34f, -2.42f), new Vector3(s * 1.20f, 4.92f, -2.12f), new Vector3(s * 0.72f, 5.40f, -1.82f), new Vector3(s * 0.22f, 5.54f, -1.65f) };
                CreateTubePathObj("RadarArchBrace" + s, transform, archPts, 0.062f, steelMat, 8);
                // aft floodlights
                var fl = CreateCyl("DeckFloodHousing" + s, transform, new Vector3(s * 1.18f, 4.36f, -2.98f), new Vector3(0.26f, 0.14f, 0.26f), darkFrameMat);
                fl.transform.localRotation = Quaternion.Euler(-58f, 0f, 0f);
                var len = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                len.name = "DeckFloodLens" + s;
                len.transform.SetParent(transform, false);
                len.transform.localPosition = new Vector3(s * 1.18f, 4.28f, -3.10f);
                len.transform.localScale = new Vector3(0.20f, 0.14f, 0.20f);
                len.GetComponent<Renderer>().sharedMaterial = ProceduralTextures.MakeEmissive(new Color(1f, 0.94f, 0.80f), 2.2f);
                Destroy(len.GetComponent<Collider>());
                // brass portholes on lower cabin sides
                foreach (float pz in new[] { -2.65f, -1.95f })
                {
                    var pf = CreateCyl("PortholeFrame" + s + "_" + pz, transform, new Vector3(s * 1.785f, 2.50f, pz), new Vector3(0.46f, 0.075f, 0.46f), brassMat);
                    pf.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    var pg = CreateCyl("PortholeGlass" + s + "_" + pz, transform, new Vector3(s * 1.835f, 2.50f, pz), new Vector3(0.34f, 0.045f, 0.34f), glassMat);
                    pg.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }
            CreateBox("RadarArchTopBar", transform, new Vector3(0f, 5.54f, -1.62f), new Vector3(2.25f, 0.10f, 0.15f), steelMat);
            var anemo = new GameObject("Anemometer");
            anemo.transform.SetParent(transform, false);
            anemo.transform.localPosition = new Vector3(0.66f, 4.52f, -1.86f);
            CreateCyl("AnemoRod", anemo.transform, new Vector3(0f, 0.28f, 0f), new Vector3(0.05f, 0.56f, 0.05f), steelMat);
            for (int k = 0; k < 3; k++)
            {
                float a = k * 2.0944f;
                CreateBox("AnemoArm" + k, anemo.transform, new Vector3(Mathf.Cos(a) * 0.15f, 0.56f, Mathf.Sin(a) * 0.15f), new Vector3(0.30f, 0.022f, 0.022f), steelMat, Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f));
                var cup = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                cup.name = "AnemoCup" + k;
                cup.transform.SetParent(anemo.transform, false);
                cup.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.30f, 0.56f, Mathf.Sin(a) * 0.30f);
                cup.transform.localScale = new Vector3(0.10f, 0.10f, 0.10f);
                cup.GetComponent<Renderer>().sharedMaterial = darkFrameMat;
                Destroy(cup.GetComponent<Collider>());
            }
            _anemometer = anemo.transform;

            // Stern jackstaff & rescue ensign on swim platform
            CreateCyl("SternJackstaffBase", transform, new Vector3(0f, 0.90f, -7.50f), new Vector3(0.13f, 0.12f, 0.13f), steelMat);
            CreateTube("SternJackstaff", transform, new Vector3(0f, 0.86f, -7.50f), new Vector3(0f, 2.78f, -7.62f), 0.026f, steelMat);
            CreateBox("SternEnsign", transform, new Vector3(0f, 2.48f, -7.94f), new Vector3(0.025f, 0.42f, 0.62f), orangeMat);
            CreateBox("SternEnsignBand", transform, new Vector3(0f, 2.48f, -7.90f), new Vector3(0.032f, 0.14f, 0.50f), whiteMat);

            // 4. Aft rescue A-frame gantry, hydraulic ram, winch drum & coiled hawser rope
            var gl = CreateCyl("GantryL", transform, new Vector3(-1.78f, 2.62f, -5.85f), new Vector3(0.17f, 2.55f, 0.17f), steelMat);
            gl.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            var gr = CreateCyl("GantryR", transform, new Vector3(1.78f, 2.62f, -5.85f), new Vector3(0.17f, 2.55f, 0.17f), steelMat);
            gr.transform.localRotation = Quaternion.Euler(7f, 0f, 0f);
            CreateBox("GantryTop", transform, new Vector3(0f, 3.88f, -5.70f), new Vector3(3.85f, 0.22f, 0.22f), steelMat);
            CreateCyl("GantrySheave", transform, new Vector3(0f, 3.74f, -5.70f), new Vector3(0.32f, 0.08f, 0.32f), darkFrameMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            CreateTube("GantryHydRam", transform, new Vector3(0f, 1.62f, -4.25f), new Vector3(0f, 2.85f, -5.15f), 0.075f, steelMat);
            CreateTube("GantryHydRod", transform, new Vector3(0f, 2.85f, -5.15f), new Vector3(0f, 3.55f, -5.62f), 0.040f, whiteMat);
            var winch = CreateCyl("WinchDrum", transform, new Vector3(0f, 1.82f, -4.65f), new Vector3(0.44f, 0.92f, 0.44f), darkFrameMat);
            winch.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            CreateBox("WinchBed", transform, new Vector3(0f, 1.55f, -4.65f), new Vector3(1.15f, 0.14f, 0.85f), steelMat);
            CreateMeshObj("HawserRopeCoil", transform, SharedTorusLifebuoy, new Vector3(-1.12f, 1.62f, -4.92f), Vector3.one * 1.08f, ropeMat, Quaternion.identity);
            // Stern towing bitt + deck rescue gear cases + upholstered aft crew bench (leather)
            CreateCyl("TowingBitt", transform, new Vector3(0f, 2.08f, -3.62f), new Vector3(0.20f, 0.30f, 0.20f), darkFrameMat);
            CreateRounded("CrewBenchBase", transform, new Vector3(0f, 1.72f, -3.92f), new Vector3(1.46f, 0.42f, 0.46f), 0.24f, navyMat);
            CreateRounded("CrewBenchCushion", transform, new Vector3(0f, 1.96f, -3.92f), new Vector3(1.52f, 0.20f, 0.50f), 0.34f, leatherMat);
            CreateRounded("CrewBenchBack", transform, new Vector3(0f, 2.20f, -3.53f), new Vector3(1.46f, 0.40f, 0.14f), 0.36f, leatherMat);
            for (int s = -1; s <= 1; s += 2)
            {
                CreateBox("RescueGearCase" + s, transform, new Vector3(s * 1.36f, 1.86f, -4.05f), new Vector3(0.62f, 0.46f, 0.98f), orangeMat);
                CreateBox("RescueCaseLatch" + s, transform, new Vector3(s * 1.36f, 2.07f, -4.05f), new Vector3(0.66f, 0.07f, 0.16f), darkFrameMat);
                CreateBox("RescueCaseStripe" + s, transform, new Vector3(s * 1.36f, 1.86f, -4.55f), new Vector3(0.64f, 0.12f, 0.04f), whiteMat);
            }

            // 5. Real hollow torus orange lifebuoys + white SOLAS reflective collars on cabin sides
            for (int side = -1; side <= 1; side += 2)
            {
                CreateMeshObj("Lifebuoy", transform, SharedTorusLifebuoy, new Vector3(side * 1.86f, 2.36f, -2.55f), Vector3.one, orangeMat, Quaternion.Euler(0f, 0f, 90f));
                CreateBox("BuoyTapeTop", transform, new Vector3(side * 1.86f, 2.68f, -2.55f), new Vector3(0.22f, 0.18f, 0.18f), whiteMat);
                CreateBox("BuoyTapeBot", transform, new Vector3(side * 1.86f, 2.04f, -2.55f), new Vector3(0.22f, 0.18f, 0.18f), whiteMat);
            }

            // 6. Hanging cylindrical pilot fenders with rope lanyards
            float[] fenderZs = { 0.9f, -2.3f, -5.1f };
            foreach (float fz in fenderZs)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    float halfBeam = Mathf.Lerp(1.95f, 2.70f, Mathf.InverseLerp(-6f, 2.2f, fz));
                    float fx = s * (halfBeam + 0.12f);
                    CreateCyl("HangingFender", transform, new Vector3(fx, 0.92f, fz), new Vector3(0.32f, 0.56f, 0.32f), whiteMat);
                    CreateCyl("FenderCapTop", transform, new Vector3(fx, 1.48f, fz), new Vector3(0.20f, 0.06f, 0.20f), navyMat);
                    CreateCyl("FenderCapBot", transform, new Vector3(fx, 0.36f, fz), new Vector3(0.20f, 0.06f, 0.20f), navyMat);
                    CreateTube("FenderLine", transform, new Vector3(fx, 1.52f, fz), new Vector3(s * (halfBeam + 0.02f), 2.15f, fz), 0.022f, ropeMat);
                }
            }

            // 7. Swept curved stainless bow guardrails following the real hull sheer curve (port + starboard)
            float[] railZs = { 2.35f, 3.15f, 4.0f, 4.8f, 5.5f, 6.2f, 6.85f, 7.4f, 7.85f, 8.08f };
            for (int s = -1; s <= 1; s += 2)
            {
                var topPts = new List<Vector3>();
                var midPts = new List<Vector3>();
                for (int i = 0; i < railZs.Length; i++)
                {
                    float z = railZs[i];
                    float hb = ProceduralMeshes.SarHalfBeam(z);
                    float sy = ProceduralMeshes.SarSheerY(z);
                    float rx = s * Mathf.Max(0.06f, hb - 0.10f);
                    topPts.Add(new Vector3(rx, sy + 0.82f, z));
                    midPts.Add(new Vector3(rx, sy + 0.44f, z));
                }
                CreateTubePathObj("BowRailTop" + s, transform, topPts, 0.036f, steelMat, 8);
                CreateTubePathObj("BowRailMid" + s, transform, midPts, 0.028f, steelMat, 8);
                for (int i = 0; i < railZs.Length - 1; i += 2)
                {
                    float z = railZs[i];
                    float hb = ProceduralMeshes.SarHalfBeam(z);
                    float sy = ProceduralMeshes.SarSheerY(z);
                    float rx = s * Mathf.Max(0.06f, hb - 0.10f);
                    CreateTube("RailStanchion" + s + "_" + i, transform, new Vector3(rx, sy - 0.05f, z), new Vector3(rx, sy + 0.82f, z), 0.030f, steelMat);
                    CreateCyl("RailBasePlate" + s + "_" + i, transform, new Vector3(rx, sy + 0.015f, z), new Vector3(0.14f, 0.035f, 0.14f), steelMat);
                }
                // Bow bitts / cleats & hawse fairleads
                CreateBox("BowCleat" + s, transform, new Vector3(s * 0.86f, 2.42f, 5.15f), new Vector3(0.11f, 0.11f, 0.46f), steelMat);
                CreateBox("BowCleatStem" + s, transform, new Vector3(s * 0.86f, 2.34f, 5.15f), new Vector3(0.08f, 0.12f, 0.12f), darkFrameMat);
                CreateCyl("SideMooringCleatA" + s, transform, new Vector3(s * 2.02f, 1.72f, -2.6f), new Vector3(0.13f, 0.07f, 0.46f), steelMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                CreateCyl("SideMooringCleatB" + s, transform, new Vector3(s * 1.90f, 1.68f, -1.4f), new Vector3(0.13f, 0.07f, 0.46f), steelMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }
            // Bow pulpit cross bars & forward pulpit hoop over anchor roller
            CreateTube("BowPulpitCrossTop", transform, new Vector3(-0.10f, ProceduralMeshes.SarSheerY(8.08f) + 0.82f, 8.08f), new Vector3(0.10f, ProceduralMeshes.SarSheerY(8.08f) + 0.82f, 8.08f), 0.036f, steelMat);
            CreateTube("BowPulpitCrossMid", transform, new Vector3(-0.10f, ProceduralMeshes.SarSheerY(8.08f) + 0.44f, 8.08f), new Vector3(0.10f, ProceduralMeshes.SarSheerY(8.08f) + 0.44f, 8.08f), 0.028f, steelMat);
            var pulpitPts = new List<Vector3> { new Vector3(0.08f, 3.40f, 8.08f), new Vector3(0.26f, 3.44f, 8.42f), new Vector3(0.26f, 3.00f, 8.62f), new Vector3(0.0f, 2.72f, 8.66f), new Vector3(-0.26f, 3.00f, 8.62f), new Vector3(-0.26f, 3.44f, 8.42f), new Vector3(-0.08f, 3.40f, 8.08f) };
            CreateTubePathObj("BowPulpitHoop", transform, pulpitPts, 0.036f, steelMat, 8);
            // Bow anchor roller, stocked plough anchor & chain runs
            CreateBox("AnchorRoller", transform, new Vector3(0f, 2.64f, 7.92f), new Vector3(0.26f, 0.12f, 0.72f), steelMat);
            CreateCyl("AnchorRollerWheel", transform, new Vector3(0f, 2.70f, 8.18f), new Vector3(0.18f, 0.07f, 0.18f), darkFrameMat).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            var anchorRoot = new GameObject("StockAnchor");
            anchorRoot.transform.SetParent(transform, false);
            anchorRoot.transform.localPosition = new Vector3(0f, 2.60f, 8.24f);
            CreateBox("AnchorShank", anchorRoot.transform, new Vector3(0f, -0.46f, 0.06f), new Vector3(0.085f, 0.95f, 0.10f), darkFrameMat);
            CreateBox("AnchorStock", anchorRoot.transform, new Vector3(0f, -0.06f, 0.0f), new Vector3(0.56f, 0.085f, 0.085f), steelMat);
            CreateBox("AnchorFlukeL", anchorRoot.transform, new Vector3(-0.22f, -0.84f, 0.10f), new Vector3(0.30f, 0.22f, 0.07f), darkFrameMat, Quaternion.Euler(0f, 0f, 24f));
            CreateBox("AnchorFlukeR", anchorRoot.transform, new Vector3(0.22f, -0.84f, 0.10f), new Vector3(0.30f, 0.22f, 0.07f), darkFrameMat, Quaternion.Euler(0f, 0f, -24f));
            var chainPts = new List<Vector3>();
            for (int i = 0; i <= 8; i++)
            {
                float t = i / 8f;
                chainPts.Add(new Vector3(Mathf.Sin(t * Mathf.PI) * 0.06f, Mathf.Lerp(2.56f, 2.66f, t) - Mathf.Sin(t * Mathf.PI) * 0.04f, Mathf.Lerp(6.35f, 8.18f, t)));
            }
            CreateTubePathObj("AnchorChain", transform, chainPts, 0.028f, darkFrameMat, 6);
            CreateBox("ChainStopper", transform, new Vector3(0f, 2.56f, 6.5f), new Vector3(0.20f, 0.16f, 0.26f), steelMat);
            // Bow / trampoline style spray deflection & foredeck hatch with hinges
            CreateBox("ForeDeckHatchRim", transform, new Vector3(0f, 2.50f, 3.55f), new Vector3(1.06f, 0.07f, 1.22f), darkFrameMat);
            CreateBox("ForeDeckHatch", transform, new Vector3(0f, 2.545f, 3.55f), new Vector3(0.92f, 0.06f, 1.08f), navyMat);
            CreateCyl("ForeHatchHandle", transform, new Vector3(0f, 2.60f, 3.55f), new Vector3(0.10f, 0.03f, 0.34f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            CreateCyl("BowBollard", transform, new Vector3(0f, 2.54f, 6.55f), new Vector3(0.24f, 0.55f, 0.24f), darkFrameMat);
            // Safety yellow deck grab stripe near stern edge
            CreateBox("AftDeckYellowStripe", transform, new Vector3(0f, 1.44f, -6.55f), new Vector3(3.1f, 0.025f, 0.14f), yellowMat);

            // Stern boarding ladder (stainless) on swim platform
            for (int s = -1; s <= 1; s += 2)
            {
                float lx = 1.18f + s * 0.26f;
                CreateTube("LadderRail" + s, transform, new Vector3(lx, 0.62f, -7.22f), new Vector3(lx, 1.75f, -7.82f), 0.030f, steelMat);
            }
            for (int r = 0; r < 4; r++)
            {
                float t = (r + 0.5f) / 4f;
                float ly = Mathf.Lerp(0.78f, 1.56f, t);
                float lz = Mathf.Lerp(-7.32f, -7.68f, t);
                CreateTube("LadderRung" + r, transform, new Vector3(0.92f, ly, lz), new Vector3(1.44f, ly, lz), 0.022f, steelMat);
            }

            // 8. Navigation lights (Port Red, Starboard Green, Masthead White) + Amber Rescue Strobe
            CreateNavLight("PortLight", new Vector3(-1.80f, 3.98f, 0.32f), new Color(1.0f, 0.18f, 0.16f), 14f, 10f);
            CreateNavLight("StarboardLight", new Vector3(1.80f, 3.98f, 0.32f), new Color(0.18f, 1.0f, 0.45f), 14f, 10f);
            CreateNavLight("MastWhite", new Vector3(0f, 6.45f, -1.72f), new Color(1.0f, 0.96f, 0.88f), 20f, 14f);
            // Navigation light housings
            CreateBox("PortLightHousing", transform, new Vector3(-1.79f, 3.98f, 0.32f), new Vector3(0.16f, 0.24f, 0.24f), darkFrameMat);
            CreateBox("StbdLightHousing", transform, new Vector3(1.79f, 3.98f, 0.32f), new Vector3(0.16f, 0.24f, 0.24f), darkFrameMat);

            var strobeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            strobeGo.transform.SetParent(transform, false);
            strobeGo.transform.localPosition = new Vector3(0f, 4.94f, -1.65f);
            strobeGo.transform.localScale = Vector3.one * 0.28f;
            _strobeMesh = strobeGo.GetComponent<Renderer>();
            _strobeMesh.sharedMaterial = ProceduralTextures.MakeEmissive(new Color(1.0f, 0.65f, 0.12f), 3.2f);
            Destroy(strobeGo.GetComponent<Collider>());
            CreateCyl("StrobeMast", transform, new Vector3(0f, 4.56f, -1.65f), new Vector3(0.10f, 0.30f, 0.10f), darkFrameMat);

            var slGo = new GameObject("StrobeLight");
            slGo.transform.SetParent(transform, false);
            slGo.transform.localPosition = new Vector3(0f, 5.05f, -1.65f);
            _strobeLight = slGo.AddComponent<Light>();
            _strobeLight.type = LightType.Point;
            _strobeLight.color = new Color(1.0f, 0.64f, 0.12f);
            _strobeLight.range = 20f;
            _strobeLight.intensity = 14f;

            // 9. Pedestal Halogen Searchlight Turret mounted on forward domed roof
            CreateCyl("SearchlightPedestal", transform, new Vector3(0f, 4.60f, 1.05f), new Vector3(0.24f, 0.42f, 0.24f), darkFrameMat);
            var turret = new GameObject("SearchlightTurret");
            turret.transform.SetParent(transform, false);
            turret.transform.localPosition = new Vector3(0f, 4.90f, 1.05f);
            SearchlightPivot = turret.transform;

            CreateBox("LampHousing", turret.transform, Vector3.zero, new Vector3(0.50f, 0.44f, 0.60f), darkFrameMat);
            CreateCyl("LampBezel", turret.transform, new Vector3(0f, 0f, 0.30f), new Vector3(0.40f, 0.055f, 0.40f), steelMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.transform.SetParent(turret.transform, false);
            bulb.transform.localPosition = new Vector3(0f, 0f, 0.315f);
            bulb.transform.localScale = Vector3.one * 0.34f;
            bulb.GetComponent<Renderer>().sharedMaterial = ProceduralTextures.MakeEmissive(new Color(1f, 0.96f, 0.85f), 3.0f);
            Destroy(bulb.GetComponent<Collider>());

            var spotGo = new GameObject("SearchlightSpot");
            spotGo.transform.SetParent(turret.transform, false);
            spotGo.transform.localPosition = new Vector3(0f, 0f, 0.38f);
            _spotLight = spotGo.AddComponent<Light>();
            _spotLight.type = LightType.Spot;
            _spotLight.color = new Color(1.0f, 0.96f, 0.86f);
            _spotLight.range = 180f;
            _spotLight.spotAngle = 34f;
            _spotLight.innerSpotAngle = 13f;
            _spotLight.shadows = LightShadows.None;

            Shader beamShader = Shader.Find("Stormwatch/VolumetricBeam");
            _beamMat = new Material(beamShader != null ? beamShader : Shader.Find("Sprites/Default"));
            _beamMat.SetColor("_Color", new Color(1.0f, 0.96f, 0.84f, 0.20f));
            _beamMat.SetFloat("_EdgeSoft", 2.2f);

            _beamMeshGo = new GameObject("SearchlightCone");
            _beamMeshGo.transform.SetParent(turret.transform, false);
            _beamMeshGo.transform.localPosition = new Vector3(0f, 0f, 0.42f);
            _beamMeshGo.AddComponent<MeshFilter>().sharedMesh = CreateBeamCone(0.22f, 13.0f, 92f, 20);
            var bmr = _beamMeshGo.AddComponent<MeshRenderer>();
            bmr.sharedMaterial = _beamMat;
            bmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            BuildWakeAndSpray();
            PushTriplanarFrame();
        }

        private void PushTriplanarFrame()
        {
            Matrix4x4 rot = Matrix4x4.Rotate(transform.rotation);
            Shader.SetGlobalVector("_ShipTriOrigin", transform.position);
            Shader.SetGlobalMatrix("_ShipTriRot", rot);
            Shader.SetGlobalMatrix("_ShipTriInvRot", Matrix4x4.Rotate(Quaternion.Inverse(transform.rotation)));
        }

        private void BuildWakeAndSpray()
        {
            Shader soft = Shader.Find("Stormwatch/SoftAdditive");
            var sprayMat = new Material(soft != null ? soft : Shader.Find("Sprites/Default"));
            sprayMat.SetTexture("_BaseMap", ProceduralTextures.SoftSprite);
            sprayMat.SetColor("_Color", new Color(0.92f, 0.96f, 1.0f, 0.72f));

            var bowGo = new GameObject("BowSpray");
            bowGo.transform.SetParent(transform, false);
            bowGo.transform.localPosition = new Vector3(0f, 0.9f, 5.8f);
            _bowSprayPS = bowGo.AddComponent<ParticleSystem>();
            var bm = _bowSprayPS.main;
            bm.simulationSpace = ParticleSystemSimulationSpace.World;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.25f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.2f);
            bm.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.5f);
            bm.gravityModifier = 0.85f;
            bm.maxParticles = 380;
            var bs = _bowSprayPS.shape;
            bs.shapeType = ParticleSystemShapeType.Cone;
            bs.angle = 36f;
            bs.radius = 1.2f;
            bs.rotation = new Vector3(-48f, 180f, 0f);
            _bowEmit = _bowSprayPS.emission;
            _bowEmit.rateOverTime = 0f;
            var bpsr = bowGo.GetComponent<ParticleSystemRenderer>();
            bpsr.material = sprayMat;

            var wakeGo = new GameObject("SternWake");
            wakeGo.transform.SetParent(transform, false);
            wakeGo.transform.localPosition = new Vector3(0f, 0.25f, -6.5f);
            _wakePS = wakeGo.AddComponent<ParticleSystem>();
            var wm = _wakePS.main;
            wm.simulationSpace = ParticleSystemSimulationSpace.World;
            wm.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            wm.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
            wm.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            wm.startColor = new Color(0.92f, 0.96f, 1.0f, 0.56f);
            wm.maxParticles = 420;
            var ws = _wakePS.shape;
            ws.shapeType = ParticleSystemShapeType.Box;
            ws.scale = new Vector3(3.2f, 0.2f, 0.8f);
            var wsol = _wakePS.sizeOverLifetime;
            wsol.enabled = true;
            wsol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 2.2f));
            var wcol = _wakePS.colorOverLifetime;
            wcol.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.86f, 0.93f, 0.98f), 1f) },
                new[] { new GradientAlphaKey(0.62f, 0f), new GradientAlphaKey(0f, 1f) });
            wcol.color = grad;
            _wakeEmit = _wakePS.emission;
            _wakeEmit.rateOverTime = 8f;
            var wpsr = wakeGo.GetComponent<ParticleSystemRenderer>();
            wpsr.material = sprayMat;

            var trailMat = new Material(soft != null ? soft : Shader.Find("Sprites/Default"));
            trailMat.SetTexture("_BaseMap", ProceduralTextures.WakeFoam);
            trailMat.SetColor("_Color", new Color(0.92f, 0.97f, 1.0f, 0.42f));
            _wakeTrailL = MakeWakeTrail("WakeL", new Vector3(-2.1f, 0.12f, -5.8f), trailMat);
            _wakeTrailR = MakeWakeTrail("WakeR", new Vector3(2.1f, 0.12f, -5.8f), trailMat);
        }

        private TrailRenderer MakeWakeTrail(string name, Vector3 localPos, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 3.6f;
            tr.startWidth = 1.6f;
            tr.endWidth = 6.2f;
            tr.minVertexDistance = 0.8f;
            tr.alignment = LineAlignment.TransformZ;
            tr.material = mat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.numCornerVertices = 2;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return tr;
        }

        public void TriggerBowSlamSpray(float intensity)
        {
            if (_bowSprayPS != null) _bowSprayPS.Emit(Mathf.RoundToInt(14 + intensity * 38));
        }

        public void Tick(float time, float dt, float forwardSpeed, WeatherPreset preset)
        {
            PushTriplanarFrame();
            if (_radarBar != null) _radarBar.Rotate(0f, dt * 195f, 0f, Space.Self);
            if (_anemometer != null) _anemometer.Rotate(0f, dt * 145f, 0f, Space.Self);

            bool strobeOn = Mathf.Repeat(time * 1.45f, 1f) < 0.22f;
            if (_strobeLight != null) _strobeLight.intensity = strobeOn ? 14f * preset.BeaconBoost : 0f;
            if (_strobeMesh != null) _strobeMesh.enabled = strobeOn;

            if (SearchlightPivot != null)
                SearchlightPivot.localRotation = Quaternion.Euler(13f, SearchlightYawDeg, 0f);

            float inten = SearchlightOn ? preset.SearchlightIntensity : 0f;
            SpotShaderIntensity = inten;
            if (_spotLight != null) _spotLight.intensity = inten * 32f;
            if (_beamMeshGo != null) _beamMeshGo.SetActive(SearchlightOn);
            if (_beamMat != null) _beamMat.SetFloat("_Intensity", preset.IsNight ? 0.56f : (preset.Id == WeatherId.Fog ? 0.42f : 0.18f));

            float spd = Mathf.Abs(forwardSpeed);
            _wakeEmit.rateOverTime = 4f + spd * 4.8f;
            _bowEmit.rateOverTime = spd > 3.5f ? (spd - 3.0f) * 3.8f : 0f;
        }

        private void CreateNavLight(string name, Vector3 pos, Color col, float range, float intensity)
        {
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = name;
            bulb.transform.SetParent(transform, false);
            bulb.transform.localPosition = pos;
            bulb.transform.localScale = Vector3.one * 0.22f;
            bulb.GetComponent<Renderer>().sharedMaterial = ProceduralTextures.MakeEmissive(col, 3.2f);
            Destroy(bulb.GetComponent<Collider>());

            var lgo = new GameObject(name + "_L");
            lgo.transform.SetParent(transform, false);
            lgo.transform.localPosition = pos;
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.range = range;
            l.intensity = intensity;
        }

        private static GameObject CreateRounded(string name, Transform parent, Vector3 pos, Vector3 size, float power, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateRoundedBoxMesh(size.x, size.y, size.z, power);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            return go;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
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
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion localRot)
        {
            var go = CreateBox(name, parent, pos, scale, mat);
            go.transform.localRotation = localRot;
            return go;
        }

        private static GameObject CreateCyl(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var mr = go.GetComponent<Renderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject CreateTube(string name, Transform parent, Vector3 a, Vector3 b, float radius, Material mat)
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

        private static GameObject CreateTubePathObj(string name, Transform parent, List<Vector3> pts, float radius, Material mat, int segs = 8)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = ProceduralMeshes.CreateTubePath(pts, radius, segs, true);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            return go;
        }

        private static GameObject CreateMeshObj(string name, Transform parent, Mesh mesh, Vector3 pos, Vector3 scale, Material mat, Quaternion rot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.castShadows = true;
            mr.receiveShadows = true;
            return go;
        }

        private static Mesh CreateBeamCone(float rNear, float rFar, float length, int segs)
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
