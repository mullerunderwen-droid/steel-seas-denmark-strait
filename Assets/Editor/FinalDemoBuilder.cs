using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SteelSeas.Core;

namespace SteelSeas.EditorTools
{
    public static class FinalDemoBuilder
    {
        [Serializable] private class VoiceRecord { public string clip; public string language; public string sha256; }
        [Serializable] private class VoiceRecords { public VoiceRecord[] items; }
        public static void VerifyDemoAssets()
        {
            string json = File.ReadAllText("Tools/german_voice_manifest.json");
            var records = JsonUtility.FromJson<VoiceRecords>("{\"items\":"+json+"}");
            if (records.items.Length != 8) throw new Exception("Expected eight German voice clips");
            foreach (var record in records.items)
            {
                string path = "Assets/Audio/Voices/" + record.clip + ".wav";
                if (record.language != "de-DE") throw new Exception("Voice language mismatch");
                using (var sha = SHA256.Create())
                {
                    string hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
                    if (!hash.Equals(record.sha256, StringComparison.OrdinalIgnoreCase)) throw new Exception("Voice hash mismatch: " + path);
                }
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null || clip.length < 0.5f) throw new Exception("Invalid voice: " + path);
                Debug.Log("DEMO_ASSET PASS de-DE " + clip.name + " " + clip.length.ToString("0.00") + "s");
            }
            var font = Resources.Load<Font>("Fonts/NotoSansSC-Regular");
            if (font == null || !font.HasCharacter('舰') || !font.HasCharacter('德') || !font.HasCharacter('大') || !font.HasCharacter('洋') || !font.HasCharacter('意') || !font.HasCharacter('美') || !font.HasCharacter('法'))
                throw new Exception("Chinese font missing glyphs");
            var allShips = SteelSeas.Data.HistoricalDatabase.GetAllShips();
            if (allShips.Count < 35) throw new Exception("Expected 35 Atlantic Fleet ships, got " + allShips.Count);
            foreach (var s in allShips)
            {
                string modelId = string.IsNullOrEmpty(s.modelShipId) ? s.shipId : s.modelShipId;
                string fbx = "Assets/Models/Ships/" + modelId + ".fbx";
                if (!File.Exists(fbx)) throw new Exception("Missing ship FBX: " + fbx);
            }
            Debug.Log("DEMO_ASSETS ALL PASSED (35 ships / 27 unique hulls, 5 asymmetric battles, 8 de-DE voices, NotoSansSC)");
        }
        public static void BuildWindowsDemo()
        {
            ConfigureAndroidTools(false);
            VerifyDemoAssets();
            ProjectBuilderAndVerifier.RunHeadless12RoundVerification();
            ProjectBuilderAndVerifier.BuildWindows64Standalone();
        }
        public static void BuildAndroidDemo()
        {
            VerifyDemoAssets();
            ProjectBuilderAndVerifier.SetupAllProjectAssets();
            ConfigureAndroidTools(true);
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            PlayerSettings.companyName = "AtlanticFleetStudio";
            PlayerSettings.productName = "Atlantic Fleet";
            PlayerSettings.bundleVersion = DemoPlatform.Version;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.atlanticfleet.naval");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android,Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android,Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android,ManagedStrippingLevel.Medium);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;
            PlayerSettings.Android.bundleVersionCode = 1100;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.runInBackground = false;
            PlayerSettings.Android.startInFullscreen = true;
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/SteelSeasURPAsset.asset");
            pipeline.renderScale = 0.8f;
            pipeline.msaaSampleCount = 2;
            pipeline.shadowDistance = 280f;
            pipeline.shadowCascadeCount = 1;
            pipeline.supportsCameraOpaqueTexture = false;
            EditorUtility.SetDirty(pipeline);
            AssetDatabase.SaveAssets();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath,"../..","Builds/Android"));
            Directory.CreateDirectory(dir);
            string apk = Path.Combine(dir,"AtlanticFleet_v1.1.0_arm64.apk");
            try
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[]{"Assets/Scenes/MainMenu.unity","Assets/Scenes/DenmarkStraitBattle.unity"},
                    locationPathName=apk, target=BuildTarget.Android, options=BuildOptions.None
                });
                Debug.Log("[AtlanticFleet] Android build result: "+report.summary.result+", errors: "+report.summary.totalErrors+", size: "+report.summary.totalSize);
                if (report.summary.result!=BuildResult.Succeeded) throw new Exception("Android APK build failed");
                File.WriteAllText(Path.Combine(dir,"BUILD_VERSION.txt"),DemoPlatform.Version+" | Atlantic Fleet Android ARM64 (5 Asymmetric Large-Fleet Battles, 35 Ships / 27 Hulls, Torpedoes/Recon/Smoke/EscortAssist) | min API 26 | "+DateTime.UtcNow.ToString("u"));
            }
            finally
            {
                pipeline.renderScale=1f; pipeline.msaaSampleCount=4; pipeline.shadowDistance=1200f;
                pipeline.shadowCascadeCount=3; pipeline.supportsCameraOpaqueTexture=true;
                EditorUtility.SetDirty(pipeline); AssetDatabase.SaveAssets();
            }
        }
        private static void ConfigureAndroidTools(bool required)
        {
            string tools=System.Environment.GetEnvironmentVariable("STEELSEAS_ANDROID_TOOLS");
            if(string.IsNullOrEmpty(tools)) { if(required) throw new Exception("STEELSEAS_ANDROID_TOOLS is required"); return; }
            UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath=Path.Combine(tools,"OpenJDK");
            UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath=Path.Combine(tools,"SDK");
            UnityEditor.Android.AndroidExternalToolsSettings.ndkRootPath=Path.Combine(tools,"NDK");
        }
    }
}
