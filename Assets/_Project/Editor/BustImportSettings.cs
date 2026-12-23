#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the CC0 bust textures under Resources/Busts:
/// _Normal -> NormalMap, _MetallicSmooth -> linear RGBA (R=metallic, A=smoothness), _BaseColor -> sRGB.
/// </summary>
public sealed class BustImportSettings : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        string p = assetPath.Replace('\\', '/');
        if (!p.Contains("Resources/Busts/")) return;
        TextureImporter ti = (TextureImporter)assetImporter;
        ti.maxTextureSize = 2048;
        ti.mipmapEnabled = true;
        ti.anisoLevel = 4;
        if (p.EndsWith("_Normal.png"))
        {
            ti.textureType = TextureImporterType.NormalMap;
            ti.sRGBTexture = false;
        }
        else if (p.EndsWith("_MetallicSmooth.png"))
        {
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
        }
        else if (p.EndsWith("_BaseColor.png"))
        {
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
        }
    }
}
#endif
