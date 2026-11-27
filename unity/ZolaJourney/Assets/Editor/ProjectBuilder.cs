using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZolaJourney.Editor
{
    public static class ProjectBuilder
    {
        static string Root=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        [MenuItem("Zola/Prepare project")]
        public static void Prepare()
        {
            Directory.CreateDirectory("Assets/Scenes");Directory.CreateDirectory("Assets/Settings");
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/JourneyRenderer.asset");
            if(renderer==null){renderer=ScriptableObject.CreateInstance<UniversalRendererData>();AssetDatabase.CreateAsset(renderer,"Assets/Settings/JourneyRenderer.asset");}
            var pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/JourneyPipeline.asset");
            if(pipeline==null){pipeline=UniversalRenderPipelineAsset.Create(renderer);AssetDatabase.CreateAsset(pipeline,"Assets/Settings/JourneyPipeline.asset");}
            pipeline.renderScale=1;pipeline.msaaSampleCount=2;pipeline.shadowDistance=45;pipeline.mainLightShadowmapResolution=1024;pipeline.supportsHDR=false;
            GraphicsSettings.defaultRenderPipeline=pipeline;QualitySettings.renderPipeline=pipeline;
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)throw new Exception("URP shader missing");
            // A referenced material retains the actual Lit variants without compiling
            // every possible URP keyword combination for runtime-generated meshes.
            Directory.CreateDirectory("Assets/Resources/Materials");
            var template=AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/Materials/JourneyLit.mat");
            if(template==null){template=new Material(shader){name="JourneyLit",enableInstancing=true};AssetDatabase.CreateAsset(template,"Assets/Resources/Materials/JourneyLit.mat");}
            template.SetTexture("_BaseMap",Resources.Load<Texture2D>("Art/limestone-albedo"));template.SetFloat("_Smoothness",.05f);EditorUtility.SetDirty(template);
            PlayerSettings.companyName="Zola Games";PlayerSettings.productName="Maceraya Yolculuk";PlayerSettings.bundleVersion="0.2.1";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android,"com.zolagames.journey");
            PlayerSettings.defaultScreenWidth=1440;PlayerSettings.defaultScreenHeight=900;PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.LandscapeLeft;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.insecureHttpOption=InsecureHttpOption.DevelopmentOnly;
            PlayerSettings.runInBackground=true;PlayerSettings.allowUnsafeCode=true;
            var settings=new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var input=settings.FindProperty("activeInputHandler");if(input!=null){input.intValue=0;settings.ApplyModifiedProperties();}
            foreach(string path in AssetDatabase.FindAssets("t:AudioClip",new[]{"Assets/Resources/Audio"}))
            {
                var importer=AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(path)) as AudioImporter;
                if(importer==null)continue;var sample=importer.defaultSampleSettings;
                if(sample.loadType==AudioClipLoadType.CompressedInMemory&&sample.compressionFormat==AudioCompressionFormat.Vorbis&&Mathf.Approximately(sample.quality,.7f))continue;
                sample.loadType=AudioClipLoadType.CompressedInMemory;sample.compressionFormat=AudioCompressionFormat.Vorbis;sample.quality=.7f;importer.defaultSampleSettings=sample;importer.SaveAndReimport();
            }
            foreach(string model in AssetDatabase.FindAssets("t:Model",new[]{"Assets/Resources/Nature"}))
            {
                var importer=AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(model)) as ModelImporter;
                if(importer!=null&&!importer.isReadable){importer.isReadable=true;importer.SaveAndReimport();}
            }
            foreach(var name in new[]{"meadow-albedo","limestone-albedo","journey-keyart"})
            {
                var texture=AssetImporter.GetAtPath("Assets/Resources/Art/"+name+".png") as TextureImporter;
                if(texture==null)continue;texture.sRGBTexture=true;texture.mipmapEnabled=name!="journey-keyart";texture.wrapMode=name=="journey-keyart"?TextureWrapMode.Clamp:TextureWrapMode.Repeat;texture.maxTextureSize=2048;
                texture.SetPlatformTextureSettings(new TextureImporterPlatformSettings{name="Android",overridden=true,maxTextureSize=1024,format=TextureImporterFormat.ASTC_6x6});texture.SaveAndReimport();
            }
            PreparePrimitiveMeshes();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var bootstrap=new GameObject("Zola Journey",typeof(JourneyClient));
            bootstrap.AddComponent<JourneySmokeTest>();
            bootstrap.AddComponent<JourneyVoiceProbe>();
            EditorSceneManager.SaveScene(scene,"Assets/Scenes/Journey.unity");
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene("Assets/Scenes/Journey.unity",true)};
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            Directory.CreateDirectory(Path.Combine(Root,"artifacts/unity-migration"));
            File.WriteAllText(Path.Combine(Root,"artifacts/unity-migration/unity-prepare.json"),new JObject{["ok"]=true,["editor"]=Application.unityVersion,["scene"]="Assets/Scenes/Journey.unity",["renderPipeline"]="URP"}.ToString());
            Debug.Log("ZOLA_PREPARE_OK");
        }
        static void PreparePrimitiveMeshes()
        {
            const string folder = "Assets/Resources/Primitives";
            Directory.CreateDirectory(folder);
            foreach (var type in new[] { PrimitiveType.Cube, PrimitiveType.Sphere, PrimitiveType.Capsule, PrimitiveType.Cylinder })
            {
                var path = folder + "/" + type + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) continue;
                var temporary = GameObject.CreatePrimitive(type);
                try
                {
                    var mesh = UnityEngine.Object.Instantiate(temporary.GetComponent<MeshFilter>().sharedMesh);
                    mesh.name = type.ToString();
                    AssetDatabase.CreateAsset(mesh, path);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(temporary);
                }
            }
        }
        [MenuItem("Zola/Build Windows")]
        public static void BuildWindows(){Prepare();Build(BuildTarget.StandaloneWindows64,Path.Combine(Root,"builds/Windows/ZolaJourney.exe"));}
        [MenuItem("Zola/Build Android")]
        public static void BuildAndroid()
        {
            PlayerSettings.SetAdditionalIl2CppArgs("--jobs=2 --bee-jobs=2");
            PlayerSettings.Android.applicationEntry=AndroidApplicationEntry.Activity;
            PlayerSettings.Android.targetSdkVersion=AndroidSdkVersions.AndroidApiLevel36;
            Prepare();
            PlayerSettings.bundleVersion = "0.2.5";
            PlayerSettings.Android.bundleVersionCode = 5;
            string output = Environment.GetEnvironmentVariable("ZOLA_ANDROID_APK");
            Build(BuildTarget.Android, string.IsNullOrEmpty(output) ? Path.Combine(Root,"builds/Android/ZolaJourney-0.2.5.apk") : output);
        }
        static void Build(BuildTarget target,string output)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            if(!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target),target))throw new Exception("Platform module not installed: "+target);
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Scenes/Journey.unity"},locationPathName=output,target=target,options=BuildOptions.Development});
            var summary=report.summary;
            File.WriteAllText(Path.Combine(Root,"artifacts/unity-migration/build-"+target+".json"),new JObject{["ok"]=summary.result==BuildResult.Succeeded,["result"]=summary.result.ToString(),["errors"]=summary.totalErrors,["warnings"]=summary.totalWarnings,["seconds"]=summary.totalTime.TotalSeconds,["bytes"]=(long)summary.totalSize,["output"]=output}.ToString());
            if(summary.result!=BuildResult.Succeeded)throw new Exception("Build failed: "+summary.result);
        }
    }
}
