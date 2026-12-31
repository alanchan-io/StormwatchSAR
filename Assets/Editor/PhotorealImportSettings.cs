using UnityEditor;
using UnityEngine;

namespace Stormwatch.Editor
{
    /// <summary>
    /// Automatically configures imported CC0 PBR texture maps and 4K HDRI skies
    /// so albedo maps are sRGB, normal/ARM/foam masks stay linear, and anisotropy is maximized.
    /// </summary>
    public class PhotorealImportSettings : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').StartsWith("Assets/Resources/Textures/")) return;
            var imp = (TextureImporter)assetImporter;
            string p = assetPath.Replace('\\', '/').ToLowerInvariant();

            bool isSky = p.Contains("/sky/") && p.EndsWith(".hdr");
            bool isNormal = p.EndsWith("/normal.jpg") || p.EndsWith("_normal.jpg") || p.EndsWith("_normal.png");
            bool isData = isNormal
                || p.EndsWith("/arm.jpg")
                || p.EndsWith("/roughness.jpg")
                || p.EndsWith("/height.jpg")
                || p.EndsWith("/foam_mask.png")
                || p.EndsWith("ocean_normal_a.png")
                || p.EndsWith("ocean_normal_b.png");
            bool isDecal = p.Contains("/decals/");
            bool isFoliage = p.Contains("/foliage/");
            bool isUi = p.Contains("/ui/");

            imp.textureType = TextureImporterType.Default;
            imp.textureShape = TextureImporterShape.Texture2D;
            imp.mipmapEnabled = !isUi;
            imp.filterMode = FilterMode.Bilinear;
            imp.anisoLevel = isSky ? 4 : (isUi ? 1 : 16);
            imp.wrapMode = (isDecal || isFoliage || isUi) ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.sRGBTexture = !(isSky || isData || isNormal || p.EndsWith("foam_mask.png") || p.EndsWith("ocean_normal_a.png") || p.EndsWith("ocean_normal_b.png"));
            imp.alphaSource = (isDecal || isFoliage || isUi) ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = isDecal || isFoliage || isUi;
            imp.textureCompression = isUi ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            imp.maxTextureSize = 4096;
            imp.npotScale = TextureImporterNPOTScale.None;
        }
    }
}
