using UnityEngine;

namespace Stormwatch.Core
{
    public static class NoiseMath
    {
        public static float Hash2(int ix, int iy)
        {
            unchecked
            {
                uint n = (uint)(ix * 374761393 + iy * 668265263);
                n = (n ^ (n >> 13)) * 1274126177u;
                n = n ^ (n >> 16);
                return (n & 0x00FFFFFFu) / 16777216f;
            }
        }

        public static float ValueNoise2(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float a = Hash2(ix, iy);
            float b = Hash2(ix + 1, iy);
            float c = Hash2(ix, iy + 1);
            float d = Hash2(ix + 1, iy + 1);

            return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
        }

        public static float Fbm2(float x, float y, int octaves = 5, float lacunarity = 2.02f, float gain = 0.5f)
        {
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * ValueNoise2(x * freq, y * freq);
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }
            return sum / norm;
        }

        public static float RidgedFbm2(float x, float y, int octaves = 4)
        {
            float sum = 0f;
            float amp = 0.55f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float n = ValueNoise2(x * freq, y * freq);
                float r = 1f - Mathf.Abs(n * 2f - 1f);
                sum += amp * r * r;
                norm += amp;
                freq *= 2.13f;
                amp *= 0.48f;
            }
            return sum / norm;
        }

        public static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
            return t * t * (3f - 2f * t);
        }

        public static float Damp(float current, float target, float lambda, float dt)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-lambda * dt));
        }

        public static float WrapAngleDeg(float a)
        {
            while (a > 180f) a -= 360f;
            while (a < -180f) a += 360f;
            return a;
        }
    }
}
