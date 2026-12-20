using UnityEditor;
using UnityEngine;

/// <summary>
/// Automatically ensures Assets/UI_Asset/Login_UI_animation_seamless.mp4 is transcoded to VP8
/// (Medium bitrate, no audio track) using Unity's built-in VideoClipImporter API so Windows builds
/// and the Editor use Unity's internal libvpx decoder instead of WMF H.264, eliminating loop-wrap
/// stalls on the 6-second 1_Login background video.
/// </summary>
[InitializeOnLoad]
public static class LoginVideoTranscodeSetup
{
    private const string TargetVideoPath = "Assets/UI_Asset/Login_UI_animation_seamless.mp4";

    static LoginVideoTranscodeSetup()
    {
        EditorApplication.delayCall += EnsureLoginVideoVp8Transcode;
    }

    [MenuItem("Tools/Pactkeeper/Apply Login Video VP8 Transcode")]
    public static void ApplyFromMenu()
    {
        EnsureLoginVideoVp8Transcode(forceLog: true);
    }

    private static void EnsureLoginVideoVp8Transcode()
    {
        EnsureLoginVideoVp8Transcode(forceLog: false);
    }

    private static void EnsureLoginVideoVp8Transcode(bool forceLog)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        var importer = AssetImporter.GetAtPath(TargetVideoPath) as VideoClipImporter;
        if (importer == null)
            return;

        VideoImporterTargetSettings settings = importer.defaultTargetSettings;
        bool alreadyConfigured =
            !importer.importAudio &&
            settings.enableTranscoding &&
            settings.codec == VideoCodec.VP8 &&
            settings.bitrateMode == VideoBitrateMode.Medium &&
            settings.resizeMode == VideoResizeMode.OriginalSize &&
            settings.spatialQuality == VideoSpatialQuality.MediumSpatialQuality;

        if (alreadyConfigured)
        {
            if (forceLog)
                Debug.Log($"[LoginVideoTranscodeSetup] Already configured for VP8 Medium (no audio): {TargetVideoPath}");
            return;
        }

        importer.importAudio = false;
        settings.enableTranscoding = true;
        settings.codec = VideoCodec.VP8;
        settings.bitrateMode = VideoBitrateMode.Medium;
        settings.resizeMode = VideoResizeMode.OriginalSize;
        settings.spatialQuality = VideoSpatialQuality.MediumSpatialQuality;
        importer.defaultTargetSettings = settings;

        importer.SaveAndReimport();
        Debug.Log($"[LoginVideoTranscodeSetup] Applied VP8 Medium transcode (importAudio=false) to {TargetVideoPath}");
    }
}
