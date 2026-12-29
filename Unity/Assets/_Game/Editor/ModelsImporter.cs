using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for what art/build.sh puts into the Models folder. Set once, when a file is new; from then on its .meta file counts.
/// </summary>
public sealed class ModelsImporter : AssetPostprocessor
{
    private const string Folder = "Assets/_Game/Models/";

    private bool IsNew => assetPath.StartsWith(Folder) && assetImporter.importSettingsMissing;

    private void OnPreprocessModel()
    {
        if (!IsNew) return;
        var importer = (ModelImporter)assetImporter;
        // Riders and their clothes keep their bones. With "None" Unity would throw the bones away.
        importer.animationType = assetPath.StartsWith(Folder + "Riders/") ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
        importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        importer.importAnimation = importer.importCameras = importer.importLights = importer.importBlendShapes = false;
        importer.isReadable = assetPath.EndsWith("/bit.fbx"); // a particle system draws nothing with a mesh it cannot read
        // All models but the snow, what is far away, the riders' bodies, their clothes and the snowboard share one material, so the phone draws them without switching. A new body needs its skin assigned by hand.
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Palette"), AssetDatabase.LoadAssetAtPath<Material>(Folder + "Palette.mat"));
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Cloth"), AssetDatabase.LoadAssetAtPath<Material>(Folder + "Riders/Cloth.mat"));
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Cloth2"), AssetDatabase.LoadAssetAtPath<Material>(Folder + "Riders/Cloth2.mat"));
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Snow"), AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Field.mat"));
        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Far"), AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Materials/Far.mat"));
    }

    private void OnPreprocessTexture()
    {
        if (!IsNew) return;
        var importer = (TextureImporter)assetImporter;
        // The riders' pictures are large and full of soft shades, where nobody sees the compression.
        importer.textureCompression = assetPath.StartsWith(Folder + "Riders/") ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
        if (assetPath.EndsWith("palette.png")) // one cell per colour: nothing may mix two cells
        {
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
        }
        else
        {
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
        }
        if (System.IO.Path.GetFileName(assetPath).StartsWith("snow_")) // numbers for the snow shaders, not colours
        {
            importer.sRGBTexture = false;
            importer.alphaIsTransparency = false;
            if (assetPath.EndsWith("snow_mark.png")) importer.wrapMode = TextureWrapMode.Clamp;
        }
    }
}
