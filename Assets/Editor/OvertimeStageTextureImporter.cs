#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public sealed class OvertimeStageTextureImporter : AssetPostprocessor
{
    private const string AssetFolder = "Assets/Resources/OvertimeStages/";

    static OvertimeStageTextureImporter()
    {
        EditorApplication.delayCall += EnsureStageSpritesAreImported;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(AssetFolder))
            return;

        Configure((TextureImporter)assetImporter);
    }

    private static void EnsureStageSpritesAreImported()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/OvertimeStages" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer || !path.StartsWith(AssetFolder))
                continue;

            bool needsImport = importer.textureType != TextureImporterType.Sprite ||
                               importer.spriteImportMode != SpriteImportMode.Single ||
                               importer.filterMode != FilterMode.Point ||
                               importer.textureCompression != TextureImporterCompression.Uncompressed ||
                               importer.mipmapEnabled;
            if (!needsImport)
                continue;

            Configure(importer);
            AssetDatabase.WriteImportSettingsIfDirty(path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }

    private static void Configure(TextureImporter importer)
    {
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
    }
}
#endif
