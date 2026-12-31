using System.Collections.Generic;
using UnityEngine;

namespace Stormwatch.Graphics
{
    /// <summary>
    /// Procedural sculpted 3D meshes with guaranteed outward-facing winding in Unity's left-handed space.
    /// Includes watertight curved V-hull, contoured deck, continuous rubber D-fender, flared freighter hull,
    /// 5-tier Nordic conifer, craggy coastal boulder, real hollow torus, ribbed life-raft canopy, and mesh combiner.
    /// </summary>
    public static class ProceduralMeshes
    {
        // Shared hull station table used by outer hull, deck, and continuous fender so pieces fit seamlessly!
        private static readonly float[] SarZ = { -6.8f, -5.6f, -4.0f, -2.0f, 0.2f, 2.2f, 4.0f, 5.5f, 6.8f, 7.75f, 8.25f };
        private static readonly float[] SarB = {  2.12f, 2.24f, 2.34f, 2.38f, 2.32f, 2.12f, 1.72f, 1.24f, 0.72f, 0.28f, 0.03f };
        private static readonly float[] SarK = { -0.92f,-1.00f,-1.08f,-1.12f,-1.08f,-0.96f,-0.74f,-0.38f, 0.12f, 0.85f, 1.65f };
        private static readonly float[] SarS = {  1.34f, 1.37f, 1.42f, 1.48f, 1.56f, 1.68f, 1.84f, 2.04f, 2.26f, 2.46f, 2.58f };

        private static float SarLerp(float[] arr, float z)
        {
            if (z <= SarZ[0]) return arr[0];
            if (z >= SarZ[SarZ.Length - 1]) return arr[arr.Length - 1];
            for (int i = 0; i < SarZ.Length - 1; i++)
            {
                if (z <= SarZ[i + 1])
                {
                    float t = (z - SarZ[i]) / (SarZ[i + 1] - SarZ[i]);
                    return Mathf.Lerp(arr[i], arr[i + 1], t);
                }
            }
            return arr[arr.Length - 1];
        }

        /// <summary>Hull half-beam at local Z station (for curved rails, portholes, flared fenders).</summary>
        public static float SarHalfBeam(float z) { return SarLerp(SarB, z); }
        /// <summary>Hull sheer height at local Z station.</summary>
        public static float SarSheerY(float z) { return SarLerp(SarS, z); }

        private static void AddOutwardTri(List<int> tris, List<Vector3> pos, int a, int b, int c, Vector3 outwardRef)
        {
            Vector3 pA = pos[a], pB = pos[b], pC = pos[c];
            Vector3 fn = Vector3.Cross(pB - pA, pC - pA);
            if (Vector3.Dot(fn, outwardRef) < 0f)
            {
                tris.Add(a); tris.Add(c); tris.Add(b);
            }
            else
            {
                tris.Add(a); tris.Add(b); tris.Add(c);
            }
        }

        private static Mesh Finalize(List<Vector3> pos, List<Vector2> uvs, List<int> tris, bool recalcNormals = true)
        {
            var m = new Mesh();
            m.SetVertices(pos);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            if (recalcNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Watertight curved Coast Guard SAR V-hull with smooth interpolated stations, fully rounded bilge,
        /// flared bow, sheer curve & closed transom. Bow = +Z.</summary>
        public static Mesh CreateRescueOuterHull()
        {
            const int HALF = 8;               // steps keel -> sheer on each side
            const int PROF = HALF * 2 + 1;
            const int STATIONS = 29;
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int n = SarZ.Length;
            for (int st = 0; st < STATIONS; st++)
            {
                float f = st / (float)(STATIONS - 1) * (n - 1);
                int i0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, n - 2);
                float t = f - i0;
                // Catmull-Rom smooth interpolation of hull stations (more curvature toward raked bow)
                float z = Cr(SarZ, i0, t), b = Cr(SarB, i0, t), ky = Cr(SarK, i0, t), sy = Cr(SarS, i0, t);
                float u = st / (float)(STATIONS - 1);
                for (int k = 0; k < PROF; k++)
                {
                    bool port = k <= HALF;
                    float tt = port ? (HALF - k) / (float)HALF : (k - HALF) / (float)HALF; // 0 keel .. 1 sheer
                    // Gently curved deep-V rounded bilge with flared topsides
                    float xr = Mathf.Pow(Mathf.Sin(tt * Mathf.PI * 0.5f), 0.66f);
                    float yr = Mathf.Pow(1f - Mathf.Cos(tt * Mathf.PI * 0.5f), 0.92f);
                    float x = port ? -b * xr : b * xr;
                    float y = ky + (sy - ky) * yr;
                    pos.Add(new Vector3(x, y, z));
                    float uu = port ? 1f - u : u;
                    uvs.Add(new Vector2(uu, tt));
                }
            }

            for (int st = 0; st < STATIONS - 1; st++)
            {
                int ra = st * PROF, rb = (st + 1) * PROF;
                float mz = (pos[ra + HALF].z + pos[rb + HALF].z) * 0.5f;
                Vector3 core = new Vector3(0f, 0.72f, Mathf.Clamp(mz, -5.8f, 6.2f));
                Vector3 outRef = new Vector3(0f, 0f, mz) - core;
                for (int p = 0; p < PROF - 1; p++)
                {
                    Vector3 centRef = (pos[ra + p] + pos[ra + p + 1] + pos[rb + p] + pos[rb + p + 1]) * 0.25f - core;
                    AddOutwardTri(tris, pos, ra + p, ra + p + 1, rb + p, Vector3.Dot(centRef, outRef) > 0 ? centRef : new Vector3(centRef.x, centRef.y + 0.6f, centRef.z));
                    AddOutwardTri(tris, pos, ra + p + 1, rb + p + 1, rb + p, centRef);
                }
            }

            // Closed transom fan
            int tc = pos.Count;
            float ky0 = SarK[0], sy0 = SarS[0];
            pos.Add(new Vector3(0f, (ky0 + sy0) * 0.5f, SarZ[0]));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int p = 0; p < PROF; p++)
            {
                int pn = (p + 1) % PROF;
                AddOutwardTri(tris, pos, tc, p, pn, Vector3.back);
            }
            return Finalize(pos, uvs, tris);
        }

        private static float Cr(float[] a, int i, float t)
        {
            int n = a.Length;
            float p0 = a[Mathf.Max(0, i - 1)], p1 = a[i], p2 = a[Mathf.Min(n - 1, i + 1)], p3 = a[Mathf.Min(n - 1, i + 2)];
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>Continuous chine spray rail / rubbing strake sweeping around the hull at the bilge shoulder.</summary>
        public static Mesh CreateChineSprayRailMesh()
        {
            var spine = new List<Vector3>();
            for (int s = 0; s < SarZ.Length; s++)
            {
                float t = 0.42f;
                float xr = Mathf.Pow(Mathf.Sin(t * Mathf.PI * 0.5f), 0.66f);
                float yr = Mathf.Pow(1f - Mathf.Cos(t * Mathf.PI * 0.5f), 0.92f);
                spine.Add(new Vector3(-SarB[s] * xr * 1.015f - 0.03f, SarK[s] + (SarS[s] - SarK[s]) * yr, SarZ[s]));
            }
            for (int s = SarZ.Length - 1; s >= 0; s--)
            {
                float t = 0.42f;
                float xr = Mathf.Pow(Mathf.Sin(t * Mathf.PI * 0.5f), 0.66f);
                float yr = Mathf.Pow(1f - Mathf.Cos(t * Mathf.PI * 0.5f), 0.92f);
                spine.Add(new Vector3(SarB[s] * xr * 1.015f + 0.03f, SarK[s] + (SarS[s] - SarK[s]) * yr, SarZ[s]));
            }
            const int RING = 6;
            float rr = 0.075f;
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i < spine.Count; i++)
            {
                Vector3 p = spine[i];
                Vector3 fwd = i == 0 ? spine[1] - p : (i == spine.Count - 1 ? p - spine[i - 1] : spine[i + 1] - spine[i - 1]);
                fwd.y = 0f; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
                Vector3 outN = Vector3.Cross(Vector3.up, fwd).normalized;
                for (int k = 0; k <= RING; k++)
                {
                    float a = k / (float)RING * 6.2831853f;
                    pos.Add(p + outN * (Mathf.Cos(a) * rr) + Vector3.up * (Mathf.Sin(a) * rr));
                    uvs.Add(new Vector2(i * 0.25f, k / (float)RING));
                }
            }
            int row = RING + 1;
            for (int i = 0; i < spine.Count - 1; i++)
            {
                Vector3 mid = (spine[i] + spine[i + 1]) * 0.5f;
                for (int k = 0; k < RING; k++)
                {
                    int i0 = i * row + k, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c0 = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f - mid;
                    AddOutwardTri(tris, pos, i0, i1, i2, c0);
                    AddOutwardTri(tris, pos, i1, i3, i2, c0);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>
        /// Superellipsoid rounded box mesh with smooth normals — used for curved marine wheelhouse walls & rounded roof shells.
        /// power ~0.35 = softly rounded box, ~0.55 = very rounded / capsule-like.
        /// </summary>
        public static Mesh CreateRoundedBoxMesh(float sx, float sy, float sz, float power = 0.42f, int lon = 30, int lat = 16)
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int iy = 0; iy <= lat; iy++)
            {
                float v = iy / (float)lat;
                float latA = -Mathf.PI * 0.5f + Mathf.PI * v;
                float cl = Mathf.Cos(latA), sl = Mathf.Sin(latA);
                float rXZ = Mathf.Sign(cl) * Mathf.Pow(Mathf.Abs(cl), power);
                float y = Mathf.Sign(sl) * Mathf.Pow(Mathf.Abs(sl), power);
                for (int ix = 0; ix <= lon; ix++)
                {
                    float u = ix / (float)lon;
                    float lonA = u * 6.2831853f;
                    float cx = Mathf.Cos(lonA), cz = Mathf.Sin(lonA);
                    float x = rXZ * Mathf.Sign(cx) * Mathf.Pow(Mathf.Abs(cx), power);
                    float z = rXZ * Mathf.Sign(cz) * Mathf.Pow(Mathf.Abs(cz), power);
                    pos.Add(new Vector3(x * sx * 0.5f, y * sy * 0.5f, z * sz * 0.5f));
                    uvs.Add(new Vector2(u, v));
                }
            }
            int row = lon + 1;
            for (int iy = 0; iy < lat; iy++)
            {
                for (int ix = 0; ix < lon; ix++)
                {
                    int i0 = iy * row + ix, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f;
                    AddOutwardTri(tris, pos, i0, i2, i1, c);
                    AddOutwardTri(tris, pos, i1, i2, i3, c);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Contoured anti-slip diamond-plate deck matching the exact SAR hull sheer outline.</summary>
        public static Mesh CreateRescueDeckMesh()
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int s = 0; s < SarZ.Length; s++)
            {
                float z = SarZ[s], b = Mathf.Max(0.02f, SarB[s] * 0.94f), y = SarS[s] + 0.04f;
                float v = (z - SarZ[0]) / (SarZ[^1] - SarZ[0]);
                pos.Add(new Vector3(-b, y, z)); uvs.Add(new Vector2(0f, v));
                pos.Add(new Vector3(0f, y + 0.11f, z)); uvs.Add(new Vector2(0.5f, v));
                pos.Add(new Vector3(b, y, z)); uvs.Add(new Vector2(1f, v));
            }
            for (int s = 0; s < SarZ.Length - 1; s++)
            {
                int a0 = s * 3, a1 = a0 + 1, a2 = a0 + 2;
                int b0 = a0 + 3, b1 = b0 + 1, b2 = b0 + 2;
                AddOutwardTri(tris, pos, a0, b0, a1, Vector3.up);
                AddOutwardTri(tris, pos, a1, b0, b1, Vector3.up);
                AddOutwardTri(tris, pos, a1, b1, a2, Vector3.up);
                AddOutwardTri(tris, pos, a2, b1, b2, Vector3.up);
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Continuous swept black heavy rubber D-fender around port -> bow -> starboard -> stern.</summary>
        public static Mesh CreateRubberFenderMesh()
        {
            var spine = new List<Vector3>();
            for (int s = 0; s < SarZ.Length; s++) spine.Add(new Vector3(-SarB[s] * 1.01f, SarS[s] - 0.18f, SarZ[s]));
            for (int s = SarZ.Length - 2; s >= 0; s--) spine.Add(new Vector3(SarB[s] * 1.01f, SarS[s] - 0.18f, SarZ[s]));
            spine.Add(spine[0]);

            const int RING = 8;
            float rW = 0.25f, rH = 0.31f;
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int i = 0; i < spine.Count; i++)
            {
                Vector3 p = spine[i];
                Vector3 fwd = i < spine.Count - 1 ? spine[i + 1] - p : p - spine[i - 1];
                fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
                Vector3 outN = Vector3.Cross(Vector3.up, fwd).normalized;
                for (int k = 0; k <= RING; k++)
                {
                    float a = k / (float)RING * 6.2831853f;
                    Vector3 offs = outN * (Mathf.Cos(a) * rW) + Vector3.up * (Mathf.Sin(a) * rH);
                    pos.Add(p + offs);
                    uvs.Add(new Vector2(i * 0.2f, k / (float)RING));
                }
            }
            int row = RING + 1;
            for (int i = 0; i < spine.Count - 1; i++)
            {
                Vector3 mid = (spine[i] + spine[i + 1]) * 0.5f;
                for (int k = 0; k < RING; k++)
                {
                    int i0 = i * row + k, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c0 = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f - mid;
                    AddOutwardTri(tris, pos, i0, i1, i2, c0);
                    AddOutwardTri(tris, pos, i1, i3, i2, c0);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Sculpted 58m flared cargo vessel hull for MV NORDHAVN. Bow = +Z.</summary>
        public static Mesh CreateFreighterHull()
        {
            float[] zS = { -27f, -20f, -10f, 0f, 10f, 18f, 24f, 28.5f, 31f };
            float[] bS = { 6.2f, 7.0f, 7.2f, 7.2f, 7.1f, 6.2f, 4.1f, 1.8f, 0.1f };
            float[] kS = { -4.0f, -4.4f, -4.5f, -4.5f, -4.4f, -4.1f, -3.5f, -1.6f, 2.5f };
            float[] sS = { 7.0f, 6.8f, 6.7f, 6.7f, 6.8f, 7.2f, 7.9f, 8.9f, 9.8f };
            const int PROF = 7;
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int s = 0; s < zS.Length; s++)
            {
                float z = zS[s], b = bS[s], ky = kS[s], sy = sS[s], cy = Mathf.Lerp(ky, sy, 0.28f);
                float u = s / (float)(zS.Length - 1) * 2.5f;
                pos.Add(new Vector3(0f, ky, z)); pos.Add(new Vector3(-b * 0.92f, cy, z)); pos.Add(new Vector3(-b, sy, z));
                pos.Add(new Vector3(0f, sy + 0.1f, z));
                pos.Add(new Vector3(b, sy, z)); pos.Add(new Vector3(b * 0.92f, cy, z)); pos.Add(new Vector3(0f, ky, z));
                float[] vc = { 0f, 0.28f, 0.96f, 1f, 0.96f, 0.28f, 0f };
                for (int p = 0; p < PROF; p++) uvs.Add(new Vector2(u, vc[p]));
            }

            for (int s = 0; s < zS.Length - 1; s++)
            {
                int ra = s * PROF, rb = (s + 1) * PROF;
                float mz = (zS[s] + zS[s + 1]) * 0.5f;
                for (int p = 0; p < PROF - 1; p++)
                {
                    Vector3 centRef = (pos[ra + p] + pos[ra + p + 1] + pos[rb + p] + pos[rb + p + 1]) * 0.25f - new Vector3(0f, 2.0f, Mathf.Clamp(mz, -22f, 22f));
                    AddOutwardTri(tris, pos, ra + p, ra + p + 1, rb + p, centRef);
                    AddOutwardTri(tris, pos, ra + p + 1, rb + p + 1, rb + p, centRef);
                }
            }
            int tc = pos.Count;
            pos.Add(new Vector3(0f, 2.2f, zS[0])); uvs.Add(new Vector2(0f, 0.5f));
            for (int p = 0; p < PROF - 1; p++)
                AddOutwardTri(tris, pos, tc, p, p + 1, Vector3.back);

            return Finalize(pos, uvs, tris);
        }

        /// <summary>Orgranic 5-tier scalloped drooping Nordic coastal spruce/pine tree mesh.</summary>
        public static Mesh CreateConiferTreeMesh(int seed = 314)
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var rng = new System.Random(seed);
            const int SEG = 9;

            for (int t = 0; t < 5; t++)
            {
                float baseY = 1.55f + t * 1.12f;
                float topY = baseY + 2.15f - t * 0.14f;
                float baseR = 2.55f - t * 0.43f;
                int apex = pos.Count;
                pos.Add(new Vector3(0f, topY, 0f)); uvs.Add(new Vector2(0.5f, 1f));
                int ringStart = pos.Count;
                for (int i = 0; i < SEG; i++)
                {
                    float a = i / (float)SEG * 6.2831853f + t * 0.35f;
                    bool tip = (i % 2) == 0;
                    float r = baseR * (tip ? 1.12f : 0.68f) * (0.90f + (float)rng.NextDouble() * 0.22f);
                    float dy = tip ? -0.42f : 0.08f;
                    pos.Add(new Vector3(Mathf.Cos(a) * r, baseY + dy, Mathf.Sin(a) * r));
                    uvs.Add(new Vector2(i / (float)SEG, 0f));
                }
                int centerBot = pos.Count;
                pos.Add(new Vector3(0f, baseY + 0.09f, 0f)); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i < SEG; i++)
                {
                    int v0 = ringStart + i, v1 = ringStart + (i + 1) % SEG;
                    Vector3 mid = pos[v0] * 0.5f + pos[v1] * 0.3f;
                    AddOutwardTri(tris, pos, apex, v0, v1, mid + Vector3.up * 1.5f);
                    AddOutwardTri(tris, pos, centerBot, v0, v1, Vector3.down * 2f);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Craggy displaced basalt rock boulder mesh.</summary>
        public static Mesh CreateRockBoulderMesh(int seed = 17)
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            const int ST = 6, SL = 8;
            for (int s = 0; s <= ST; s++)
            {
                float v = s / (float)ST, phi = v * Mathf.PI;
                for (int i = 0; i <= SL; i++)
                {
                    float u = i / (float)SL, th = u * 6.2831853f;
                    float nx = Mathf.Sin(phi) * Mathf.Cos(th), ny = Mathf.Cos(phi), nz = Mathf.Sin(phi) * Mathf.Sin(th);
                    float n = Core.NoiseMath.Fbm2(nx * 2.2f + seed * 3.1f, nz * 2.2f + ny * 1.8f, 3);
                    float rad = 0.72f + n * 0.46f;
                    pos.Add(new Vector3(nx * rad * 1.18f, ny * rad * 0.76f, nz * rad * 1.08f));
                    uvs.Add(new Vector2(u, v));
                }
            }
            int row = SL + 1;
            for (int s = 0; s < ST; s++)
                for (int i = 0; i < SL; i++)
                {
                    int i0 = s * row + i, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f;
                    AddOutwardTri(tris, pos, i0, i1, i2, c);
                    AddOutwardTri(tris, pos, i1, i3, i2, c);
                }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Real hollow torus for lifebuoys, raft pontoons, lighthouse gallery railing, and rope coils.</summary>
        public static Mesh CreateTorus(float majorR, float minorR, int majSegs = 24, int minSegs = 10)
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= majSegs; i++)
            {
                float u = i / (float)majSegs, th = u * 6.2831853f;
                float ct = Mathf.Cos(th), st = Mathf.Sin(th);
                for (int j = 0; j <= minSegs; j++)
                {
                    float v = j / (float)minSegs, ph = v * 6.2831853f;
                    float cp = Mathf.Cos(ph), sp = Mathf.Sin(ph);
                    float r = majorR + minorR * cp;
                    pos.Add(new Vector3(r * ct, minorR * sp, r * st));
                    uvs.Add(new Vector2(u * 4f, v));
                }
            }
            int row = minSegs + 1;
            for (int i = 0; i < majSegs; i++)
                for (int j = 0; j < minSegs; j++)
                {
                    int i0 = i * row + j, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 th = (pos[i0] + pos[i2]) * 0.5f;
                    Vector3 ringCenter = new Vector3(th.x, 0f, th.z).normalized * majorR;
                    Vector3 c = th - ringCenter;
                    AddOutwardTri(tris, pos, i0, i2, i1, c);
                    AddOutwardTri(tris, pos, i1, i2, i3, c);
                }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Arched octagonal inflatable SAR life-raft canopy.</summary>
        public static Mesh CreateRaftCanopyMesh()
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            const int ST = 5, SL = 8;
            for (int s = 0; s <= ST; s++)
            {
                float v = s / (float)ST, phi = v * Mathf.PI * 0.52f;
                float r = Mathf.Sin(phi) * 1.72f;
                float y = Mathf.Cos(phi) * 1.48f;
                for (int i = 0; i <= SL; i++)
                {
                    float u = i / (float)SL, th = u * 6.2831853f;
                    pos.Add(new Vector3(Mathf.Cos(th) * r, y, Mathf.Sin(th) * r));
                    uvs.Add(new Vector2(u, v));
                }
            }
            int row = SL + 1;
            for (int s = 0; s < ST; s++)
                for (int i = 0; i < SL; i++)
                {
                    int i0 = s * row + i, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f;
                    // Outward from raft center (0, 0.4, 0)
                    Vector3 refOut = c - new Vector3(0f, 0.35f, 0f);
                    AddOutwardTri(tris, pos, i0, i1, i2, refOut);
                    AddOutwardTri(tris, pos, i1, i3, i2, refOut);
                }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Tapered Nordic spruce trunk with basal root flare (bark mapped via triplanar PBR).</summary>
        public static Mesh CreateSpruceTrunkMesh()
        {
            const int SEG = 9;
            float[] ys = { 0.0f, 0.45f, 1.4f, 3.2f, 6.0f, 9.2f, 12.2f, 13.4f };
            float[] rs = { 0.48f, 0.34f, 0.27f, 0.22f, 0.16f, 0.10f, 0.05f, 0.018f };
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int r = 0; r < ys.Length; r++)
            {
                float y = ys[r], rad = rs[r];
                for (int i = 0; i <= SEG; i++)
                {
                    float a = i / (float)SEG * 6.2831853f;
                    // subtle irregular buttress flare near base
                    float flare = 1f + 0.14f * Mathf.Sin(a * 3f + y * 0.4f) * Mathf.Clamp01(1f - y / 1.6f);
                    pos.Add(new Vector3(Mathf.Cos(a) * rad * flare, y, Mathf.Sin(a) * rad * flare));
                    uvs.Add(new Vector2(i / (float)SEG * 2f, y * 0.35f));
                }
            }
            int row = SEG + 1;
            for (int r = 0; r < ys.Length - 1; r++)
            {
                for (int i = 0; i < SEG; i++)
                {
                    int i0 = r * row + i, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f;
                    Vector3 outRef = new Vector3(c.x, 0f, c.z);
                    AddOutwardTri(tris, pos, i0, i1, i2, outRef);
                    AddOutwardTri(tris, pos, i1, i3, i2, outRef);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>
        /// Realistic multi-whorl Nordic spruce crown built from dozens of alpha-cutout drooping bough cards
        /// (2-3 crossed tilted cards per branch) for dense, layered, photoreal foliage silhouettes.
        /// uv2.x carries wind weight (0 at trunk root -> 1 at branch tip).
        /// </summary>
        public static Mesh CreateSpruceFoliageMesh(int seed = 7, bool lite = false)
        {
            var rng = new System.Random(seed);
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var uv2s = new List<Vector2>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            Vector3 crownCenter = new Vector3(0f, 5.4f, 0f);

            void AddCard(Vector3 dir, float baseY, float length, float width, float droop, float roll, float twist = 0f)
            {
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
                dir.Normalize();
                Vector3 side0 = Vector3.Cross(Vector3.up, dir).normalized;
                Vector3 side = Quaternion.AngleAxis(roll, dir) * side0;
                float[] fr = { 0.0f, 0.50f, 1.0f };
                float[] wr = { 0.40f, 1.0f, 0.56f };
                float[] yy = { 0.16f, 0.16f - droop * length * 0.36f, 0.16f - droop * length };
                float[] uu = { 0.0f, 0.50f, 1.0f };
                int start = pos.Count;
                for (int k = 0; k < 3; k++)
                {
                    float rr = Mathf.Lerp(0.08f, length, fr[k]);
                    Vector3 c = dir * rr + Vector3.up * (baseY + yy[k]);
                    if (k < 2 && twist != 0f)
                        c += Vector3.Cross(Vector3.up, dir) * (Mathf.Sin(twist) * rr * 0.08f);
                    float halfW = width * wr[k] * 0.5f;
                    Vector3 l = c - side * halfW;
                    Vector3 r = c + side * halfW;
                    pos.Add(l); pos.Add(r);
                    uvs.Add(new Vector2(uu[k], 0f)); uvs.Add(new Vector2(uu[k], 1f));
                    uv2s.Add(new Vector2(uu[k], 0f)); uv2s.Add(new Vector2(uu[k], 0f));
                    Vector3 nl = Vector3.Normalize((l - crownCenter) * 0.55f + Vector3.up * 0.55f);
                    Vector3 nr = Vector3.Normalize((r - crownCenter) * 0.55f + Vector3.up * 0.55f);
                    norms.Add(nl); norms.Add(nr);
                }
                for (int k = 0; k < 2; k++)
                {
                    int b = start + k * 2;
                    tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                    tris.Add(b + 1); tris.Add(b + 3); tris.Add(b + 2);
                }
            }

            int WHORLS = lite ? 6 : 12;
            for (int w = 0; w < WHORLS; w++)
            {
                float t = w / (float)(WHORLS - 1);
                float y = Mathf.Lerp(1.55f, 12.15f, Mathf.Pow(t, 0.92f));
                float R = Mathf.Lerp(3.75f, 0.62f, Mathf.Pow(t, 0.86f)) * (lite ? 1.22f : 1f);
                int nb = lite ? 4 : (t < 0.18f ? 7 : (t > 0.86f ? 4 : 6));
                float angOff = (float)rng.NextDouble() * 6.2831853f + w * 0.67f;
                for (int b = 0; b < nb; b++)
                {
                    float ang = angOff + b * 6.2831853f / nb + ((float)rng.NextDouble() - 0.5f) * 0.42f;
                    Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    float len = R * (0.82f + 0.36f * (float)rng.NextDouble());
                    float droop = Mathf.Lerp(0.42f, 0.16f, t) * (0.82f + 0.36f * (float)rng.NextDouble());
                    float yw = y + ((float)rng.NextDouble() - 0.5f) * 0.38f;
                    float cw = len * (lite ? 1.32f : 0.80f);

                    AddCard(dir, yw, len, cw, droop, ((float)rng.NextDouble() - 0.5f) * 0.5f, 0.6f);
                    // crossed card tilted ~60 deg: adds real 3D volume from every camera angle (detailed mesh only)
                    if (!lite)
                    {
                        Vector3 dir2 = Quaternion.AngleAxis(((float)rng.NextDouble() - 0.5f) * 0.35f, Vector3.up) * dir;
                        AddCard(dir2, yw + 0.05f, len * 0.93f, cw * 0.64f, droop * 1.08f, 1.05f + ((float)rng.NextDouble() - 0.5f) * 0.35f, -0.5f);
                    }
                    // third steeper card low on the crown for full, lush skirt
                    if (!lite && w < 6 && (b % 2 == 0))
                    {
                        Vector3 dir3 = Quaternion.AngleAxis(0.25f * (b % 2 == 0 ? 1f : -1f), Vector3.up) * dir;
                        AddCard(dir3, yw - 0.08f, len * 0.84f, cw * 0.55f, droop * 1.22f, -1.0f + ((float)rng.NextDouble() - 0.5f) * 0.35f, 0.4f);
                    }
                }
            }

            // Vertical leader spire cards at the very top
            for (int s = 0; s < 2; s++)
            {
                float a = s * Mathf.PI * 0.5f + 0.3f;
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                int start = pos.Count;
                Vector3[] cs = {
                    new Vector3(0f, 11.45f, 0f) - side * 0.38f, new Vector3(0f, 11.45f, 0f) + side * 0.38f,
                    new Vector3(0f, 12.65f, 0f) - side * 0.32f, new Vector3(0f, 12.65f, 0f) + side * 0.32f,
                    new Vector3(0f, 13.75f, 0f) - side * 0.06f, new Vector3(0f, 13.75f, 0f) + side * 0.06f
                };
                float[] us = { 0.0f, 0.5f, 1.0f };
                for (int k = 0; k < 3; k++)
                {
                    pos.Add(cs[k * 2]); pos.Add(cs[k * 2 + 1]);
                    uvs.Add(new Vector2(us[k], 0f)); uvs.Add(new Vector2(us[k], 1f));
                    uv2s.Add(new Vector2(us[k], 0f)); uv2s.Add(new Vector2(us[k], 0f));
                    norms.Add(Vector3.up); norms.Add(Vector3.up);
                }
                for (int k = 0; k < 2; k++)
                {
                    int bb = start + k * 2;
                    tris.Add(bb); tris.Add(bb + 1); tris.Add(bb + 2);
                    tris.Add(bb + 1); tris.Add(bb + 3); tris.Add(bb + 2);
                }
            }

            var m = new Mesh();
            m.indexFormat = pos.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(pos);
            m.SetUVs(0, uvs);
            m.SetUVs(1, uv2s);
            m.SetNormals(norms);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Crossed alpha-card coastal grass / fern tuft clump (uv2.x = height for wind sway).</summary>
        public static Mesh CreateGrassTuftMesh()
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var uv2s = new List<Vector2>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            int planes = 3;
            for (int p = 0; p < planes; p++)
            {
                float a = p * Mathf.PI / planes + 0.2f;
                float sc = p == 2 ? 0.8f : 1.0f;
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.58f * sc);
                Vector3 fw = new Vector3(Mathf.Sin(a), 0f, -Mathf.Cos(a)) * (0.14f * sc);
                float h = 0.95f * sc;
                int b = pos.Count;
                Vector3[] v = { -side - Vector3.up * 0.06f, side - Vector3.up * 0.06f, side + Vector3.up * h + fw, -side + Vector3.up * h + fw };
                Vector2[] uv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                for (int i = 0; i < 4; i++)
                {
                    pos.Add(v[i]);
                    uvs.Add(uv[i]);
                    uv2s.Add(new Vector2(uv[i].y, 0f));
                    norms.Add(Vector3.up);
                }
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            var m = new Mesh();
            m.SetVertices(pos); m.SetUVs(0, uvs); m.SetUVs(1, uv2s); m.SetNormals(norms); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Crossed alpha-card leafy shrub cluster for forest understory.</summary>
        public static Mesh CreateShrubMesh()
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var uv2s = new List<Vector2>();
            var norms = new List<Vector3>();
            var tris = new List<int>();
            int planes = 3;
            for (int p = 0; p < planes; p++)
            {
                float a = p * Mathf.PI / planes + 0.5f;
                float sc = p == 2 ? 0.85f : 1.0f;
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.95f * sc);
                Vector3 fw = new Vector3(Mathf.Sin(a), 0f, -Mathf.Cos(a)) * (0.26f * sc);
                int b = pos.Count;
                Vector3[] v = { -side - Vector3.up * 0.08f, side - Vector3.up * 0.08f, side + Vector3.up * 1.52f * sc + fw, -side + Vector3.up * 1.52f * sc + fw };
                Vector2[] uv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                for (int i = 0; i < 4; i++)
                {
                    pos.Add(v[i]);
                    uvs.Add(uv[i]);
                    uv2s.Add(new Vector2(uv[i].y, 0f));
                    norms.Add(Vector3.up);
                }
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            var m = new Mesh();
            m.SetVertices(pos); m.SetUVs(0, uvs); m.SetUVs(1, uv2s); m.SetNormals(norms); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Heavy-duty inflatable Hypalon RIB collar wrapping port -> bow -> starboard gunwale of the SAR 104.
        /// Gives the vessel a real rigid-inflatable rescue craft silhouette and hides blocky deck edges.
        /// </summary>
        public static Mesh CreateRibCollarMesh()
        {
            var spine = new List<Vector3>();
            for (int s = 0; s < SarZ.Length; s++)
                spine.Add(new Vector3(-SarB[s] * 1.035f - 0.015f, SarS[s] + 0.13f, SarZ[s]));
            spine.Add(new Vector3(0f, SarS[SarS.Length - 1] + 0.30f, SarZ[SarZ.Length - 1] + 0.46f));
            for (int s = SarZ.Length - 1; s >= 0; s--)
                spine.Add(new Vector3(SarB[s] * 1.035f + 0.015f, SarS[s] + 0.13f, SarZ[s]));

            const int RING = 12;
            float rW = 0.31f, rH = 0.33f;
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int i = 0; i < spine.Count; i++)
            {
                Vector3 p = spine[i];
                Vector3 fwd = i == 0 ? spine[1] - p : (i == spine.Count - 1 ? p - spine[i - 1] : spine[i + 1] - spine[i - 1]);
                fwd.y = 0f;
                fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
                Vector3 outN = Vector3.Cross(Vector3.up, fwd).normalized;
                // bow point ring flares slightly fuller
                float bulge = (i == SarZ.Length) ? 1.16f : 1.0f;
                for (int k = 0; k <= RING; k++)
                {
                    float a = k / (float)RING * 6.2831853f;
                    Vector3 offs = outN * (Mathf.Cos(a) * rW * bulge) + Vector3.up * (Mathf.Sin(a) * rH * bulge);
                    pos.Add(p + offs);
                    uvs.Add(new Vector2(i * 0.32f, k / (float)RING));
                }
            }
            int row = RING + 1;
            for (int i = 0; i < spine.Count - 1; i++)
            {
                Vector3 mid = (spine[i] + spine[i + 1]) * 0.5f;
                for (int k = 0; k < RING; k++)
                {
                    int i0 = i * row + k, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c0 = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f - mid;
                    AddOutwardTri(tris, pos, i0, i1, i2, c0);
                    AddOutwardTri(tris, pos, i1, i3, i2, c0);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Curved tapered gull wing/body mesh (side = -1 left, +1 right).</summary>
        public static Mesh CreateGullWingMesh(float side)
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            // 3 span stations with swept back leading edge and curved camber
            float[] sp = { 0.05f, 0.62f, 1.25f };
            float[] lead = { 0.14f, 0.10f, -0.10f };
            float[] trail = { -0.16f, -0.14f, -0.28f };
            float[] elev = { 0.02f, 0.10f, 0.02f };
            float[] thick = { 0.05f, 0.028f, 0.010f };
            for (int i = 0; i < 3; i++)
            {
                float x = side * sp[i];
                pos.Add(new Vector3(x, elev[i], lead[i])); uvs.Add(new Vector2(i / 2f, 1f));
                pos.Add(new Vector3(x, elev[i] + thick[i] * 0.5f, (lead[i] + trail[i]) * 0.5f)); uvs.Add(new Vector2(i / 2f, 0.5f));
                pos.Add(new Vector3(x, elev[i], trail[i])); uvs.Add(new Vector2(i / 2f, 0f));
            }
            Vector3 upRef = Vector3.up;
            for (int i = 0; i < 2; i++)
            {
                int a = i * 3, b = a + 3;
                AddOutwardTri(tris, pos, a, a + 1, b, upRef);
                AddOutwardTri(tris, pos, a + 1, b + 1, b, upRef);
                AddOutwardTri(tris, pos, a + 1, a + 2, b + 1, upRef);
                AddOutwardTri(tris, pos, a + 2, b + 2, b + 1, upRef);
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Smooth tapered cylinder / lighthouse tower with clean 0..1 vertical UVs and optional end caps.</summary>
        public static Mesh CreateTaperedCylinder(float rBottom, float rTop, float height, int segs = 32, bool capTop = true, bool capBottom = true, float uvTileU = 1f, float uvTileV = 1f)
        {
            var pos = new List<Vector3>();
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
                    pos.Add(new Vector3(Mathf.Cos(a) * r, py, Mathf.Sin(a) * r));
                    uvs.Add(new Vector2(u * uvTileU, y * uvTileV));
                }
            }
            int row = segs + 1;
            for (int i = 0; i < segs; i++)
            {
                int i0 = i, i1 = i + 1, i2 = i + row, i3 = i + row + 1;
                Vector3 mid = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f;
                Vector3 outRef = new Vector3(mid.x, 0f, mid.z);
                AddOutwardTri(tris, pos, i0, i2, i1, outRef);
                AddOutwardTri(tris, pos, i1, i2, i3, outRef);
            }
            if (capTop)
            {
                int c = pos.Count;
                pos.Add(new Vector3(0f, height, 0f)); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i < segs; i++)
                {
                    int a = row + i, b = row + i + 1;
                    AddOutwardTri(tris, pos, c, a, b, Vector3.up);
                }
            }
            if (capBottom)
            {
                int c = pos.Count;
                pos.Add(Vector3.zero); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i < segs; i++)
                {
                    int a = i, b = i + 1;
                    AddOutwardTri(tris, pos, c, a, b, Vector3.down);
                }
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Continuous smooth round tube swept along an arbitrary 3D polyline (stainless rails, ropes, cables).</summary>
        public static Mesh CreateTubePath(IList<Vector3> pts, float radius, int segs = 8, bool capEnds = true)
        {
            var pos = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            int n = pts.Count;
            if (n < 2) return Finalize(pos, uvs, tris);
            Vector3 prevN = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = pts[i];
                Vector3 tan = i == 0 ? pts[1] - p : (i == n - 1 ? p - pts[i - 1] : pts[i + 1] - pts[i - 1]);
                tan = tan.sqrMagnitude > 1e-8f ? tan.normalized : Vector3.forward;
                Vector3 refUp = Mathf.Abs(Vector3.Dot(tan, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
                Vector3 nrm = Vector3.Cross(tan, refUp).normalized;
                if (prevN != Vector3.zero)
                {
                    Vector3 proj = Vector3.Cross(tan, Vector3.Cross(prevN, tan));
                    if (proj.sqrMagnitude > 1e-6f) nrm = proj.normalized;
                }
                prevN = nrm;
                Vector3 bin = Vector3.Cross(tan, nrm).normalized;
                for (int k = 0; k <= segs; k++)
                {
                    float a = k / (float)segs * 6.2831853f;
                    Vector3 off = nrm * (Mathf.Cos(a) * radius) + bin * (Mathf.Sin(a) * radius);
                    pos.Add(p + off);
                    uvs.Add(new Vector2(i / (float)(n - 1) * 2f, k / (float)segs));
                }
            }
            int row = segs + 1;
            for (int i = 0; i < n - 1; i++)
            {
                Vector3 mid = (pts[i] + pts[i + 1]) * 0.5f;
                for (int k = 0; k < segs; k++)
                {
                    int i0 = i * row + k, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    Vector3 c0 = (pos[i0] + pos[i1] + pos[i2] + pos[i3]) * 0.25f - mid;
                    AddOutwardTri(tris, pos, i0, i1, i2, c0);
                    AddOutwardTri(tris, pos, i1, i3, i2, c0);
                }
            }
            if (capEnds)
            {
                // tiny end caps
                int c0i = pos.Count; pos.Add(pts[0]); uvs.Add(new Vector2(0f, 0.5f));
                for (int k = 0; k < segs; k++) AddOutwardTri(tris, pos, c0i, k, k + 1, pts[0] - pts[1]);
                int c1i = pos.Count; pos.Add(pts[n - 1]); uvs.Add(new Vector2(1f, 0.5f));
                int baseRow = (n - 1) * row;
                for (int k = 0; k < segs; k++) AddOutwardTri(tris, pos, c1i, baseRow + k, baseRow + k + 1, pts[n - 1] - pts[n - 2]);
            }
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Extruded triangular prism (gable wall): apex at +Y, base on Y=0, extruded along Z from 0..depth.</summary>
        public static Mesh CreateTriPrism(float width, float height, float depth)
        {
            float hw = width * 0.5f;
            Vector3 a = new Vector3(-hw, 0f, 0f), b = new Vector3(hw, 0f, 0f), c = new Vector3(0f, height, 0f);
            Vector3 a2 = a + new Vector3(0f, 0f, depth), b2 = b + new Vector3(0f, 0f, depth), c2 = c + new Vector3(0f, 0f, depth);
            var pos = new List<Vector3> { a, b, c, a2, b2, c2 };
            var uvs = new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 1) };
            var tris = new List<int>();
            AddOutwardTri(tris, pos, 0, 1, 2, Vector3.back);
            AddOutwardTri(tris, pos, 3, 4, 5, Vector3.forward);
            AddOutwardTri(tris, pos, 0, 3, 1, Vector3.down); AddOutwardTri(tris, pos, 1, 3, 4, Vector3.down);
            AddOutwardTri(tris, pos, 0, 2, 3, new Vector3(-1f, 0.5f, 0f)); AddOutwardTri(tris, pos, 2, 5, 3, new Vector3(-1f, 0.5f, 0f));
            AddOutwardTri(tris, pos, 1, 4, 2, new Vector3(1f, 0.5f, 0f)); AddOutwardTri(tris, pos, 2, 4, 5, new Vector3(1f, 0.5f, 0f));
            return Finalize(pos, uvs, tris);
        }

        /// <summary>Combines multiple transformed instances of a mesh into a single high-performance static Mesh.</summary>
        public static Mesh CombineInstances(Mesh source, List<Matrix4x4> matrices)
        {
            var combines = new CombineInstance[matrices.Count];
            for (int i = 0; i < matrices.Count; i++)
            {
                combines[i].mesh = source;
                combines[i].transform = matrices[i];
            }
            var combined = new Mesh();
            // Always use 32-bit indices: combined forests / boulders easily exceed 65k vertices.
            combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            combined.CombineMeshes(combines, true, true);
            combined.RecalculateBounds();
            return combined;
        }
    }
}
