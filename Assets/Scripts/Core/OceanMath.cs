using UnityEngine;

namespace Stormwatch.Core
{
    /// <summary>
    /// Exact 1-to-1 C# mirror of the 8 Gerstner waves in Assets/Shaders/GerstnerWaveOcean.shader.
    /// Guarantees that vessel buoyancy probes, life rafts, and buoys match visible wave crests!
    /// </summary>
    public static class OceanMath
    {
        private struct WaveSpec
        {
            public float Dx, Dz, Amp, Len, Steep, SpeedMul;
            public WaveSpec(float dx, float dz, float amp, float len, float steep, float speedMul)
            {
                Dx = dx; Dz = dz; Amp = amp; Len = len; Steep = steep; SpeedMul = speedMul;
            }
        }

        private const float G = 9.81f;

        private static readonly WaveSpec[] Waves = new WaveSpec[]
        {
            new WaveSpec( 0.86f,  0.51f, 0.72f, 58.0f, 0.34f, 1.00f),
            new WaveSpec( 0.42f,  0.91f, 0.48f, 41.0f, 0.32f, 1.04f),
            new WaveSpec( 0.97f, -0.24f, 0.32f, 29.0f, 0.30f, 0.98f),
            new WaveSpec(-0.28f,  0.96f, 0.24f, 22.0f, 0.28f, 1.08f),
            new WaveSpec( 0.65f, -0.76f, 0.16f, 15.5f, 0.26f, 1.12f),
            new WaveSpec(-0.72f,  0.69f, 0.12f, 11.2f, 0.24f, 1.16f),
            new WaveSpec( 0.22f, -0.97f, 0.08f,  8.4f, 0.20f, 1.20f),
            new WaveSpec(-0.94f, -0.34f, 0.06f,  6.2f, 0.18f, 1.25f),
        };

        public static void SampleWave(
            float wx, float wz, float time, float waveScale, float speedScale,
            float waterDepthMeters, out float height, out Vector3 normal)
        {
            float distEdge = Mathf.Sqrt(wx * wx + wz * wz);
            float horizonFade = 1f - NoiseMath.SmoothStep(2000f, 5400f, distEdge);
            float shoreDamp = Mathf.Lerp(0.28f, 1f, NoiseMath.SmoothStep(0f, 8.5f, waterDepthMeters));
            float localScale = waveScale * shoreDamp * horizonFade;

            float t = time * speedScale;
            float y = 0f;
            float nx = 0f;
            float ny = 1f;
            float nz = 0f;

            for (int i = 0; i < Waves.Length; i++)
            {
                WaveSpec w = Waves[i];
                float k = 6.2831853f / w.Len;
                float c = Mathf.Sqrt(G / k) * w.SpeedMul;
                float a = w.Amp * localScale;
                float phase = k * (w.Dx * wx + w.Dz * wz) - k * c * t;
                float s = Mathf.Sin(phase);
                float cs = Mathf.Cos(phase);
                float ka = k * a;

                y += a * s;
                nx -= w.Dx * ka * cs;
                nz -= w.Dz * ka * cs;
                ny -= w.Steep * ka * s;
            }

            height = y;
            normal = new Vector3(nx, ny, nz).normalized;
        }
    }
}
