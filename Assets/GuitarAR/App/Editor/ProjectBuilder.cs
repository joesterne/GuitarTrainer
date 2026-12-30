using System;
using System.IO;
using System.Linq;
using GuitarAR.Hands;
using GuitarAR.MetaXR;
using GuitarAR.Modes.TrackingCheck;
using Oculus.Interaction.Editor.QuickActions;
using Oculus.Interaction.OVR.Editor.QuickActions;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace GuitarAR.App.EditorTools
{
    /// <summary>
    /// Rebuilds the generated parts of the project from code, and makes builds. The scene is
    /// generated, so change it here instead of by hand, or your changes are lost at the next rebuild.
    /// </summary>
    public static class ProjectBuilder
    {
        public const string PackageName = "com.joesterne.guitararpractice";
        public const string ScenePath = "Assets/GuitarAR/App/GuitarAR.unity";
        public const string ApkPath = "Builds/GuitarARPractice.apk";
        const string SettingsFolder = "Assets/GuitarAR/App/Settings";
        const string HandMaterialPath = "Assets/GuitarAR/Hands/GiantHand.mat";
        const string TrackingCheckPrefab = "Assets/GuitarAR/Modes/TrackingCheck/Resources/GuitarARModes/TrackingCheck.prefab";

        [MenuItem("Guitar AR/1. Apply project settings")]
        public static void ApplySettings()
        {
            PlayerSettings.companyName = "Joe Sterne";
            PlayerSettings.productName = "Guitar AR Practice";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageName);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });

            ApplyRenderPipeline();

            OVRProjectConfig config = OVRProjectConfig.CachedProjectConfig;
            config.targetDeviceTypes = new System.Collections.Generic.List<OVRProjectConfig.DeviceType>
            {
                OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S, OVRProjectConfig.DeviceType.VRGlasses
            };
            // Hands are the main input. Controllers stay optional, for people who prefer them in menus.
            config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
            // Meta advises starting with Low. The tracking check compares it with Fast Motion Mode at run time.
            config.handTrackingFrequency = OVRProjectConfig.HandTrackingFrequency.LOW;
            config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
            OVRProjectConfig.CommitProjectConfig(config);

            OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(silentMode: true);
            AssetDatabase.SaveAssets();
        }

        static void ApplyRenderPipeline()
        {
            Directory.CreateDirectory(SettingsFolder);
            string rendererPath = SettingsFolder + "/Renderer.asset";
            string pipelinePath = SettingsFolder + "/RenderPipeline.asset";

            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
            }
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, pipelinePath);
            }
            pipeline.msaaSampleCount = 4;
            pipeline.supportsHDR = false;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            var serialized = new SerializedObject(pipeline);
            serialized.FindProperty("m_MainLightShadowsSupported").boolValue = false;
            serialized.FindProperty("m_AdditionalLightsRenderingMode").intValue = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int level = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(level, false);
        }

        [MenuItem("Guitar AR/2. Rebuild scene")]
        public static void BuildScene()
        {
            Material handMaterial = GetHandMaterial();
            BuildTrackingCheckPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Color.white;

            OVRQuickActionsAPI.AddOVRInteractionRig();
            var rig = Object.FindAnyObjectByType<OVRCameraRig>();
            ConfigureRig(rig);

            var app = new GameObject("Guitar AR");
            var hands = app.AddComponent<HandTracker>();
            var modes = new GameObject("Modes").AddComponent<ModeHost>();
            modes.transform.SetParent(app.transform, false);

            var stage = new GameObject("Giant Hands").AddComponent<GiantHandStage>();
            stage.transform.SetParent(app.transform, false);
            stage.Configure(hands, rig.centerEyeAnchor, handMaterial);

            var metaHands = app.AddComponent<MetaHandPoseSource>();
            OVRHand left = MakeHandReader(rig, OVRHand.Hand.HandLeft, OVRSkeleton.SkeletonType.XRHandLeft);
            OVRHand right = MakeHandReader(rig, OVRHand.Hand.HandRight, OVRSkeleton.SkeletonType.XRHandRight);
            Assign(metaHands, ("leftHand", left), ("rightHand", right),
                ("leftSkeleton", left.GetComponent<OVRSkeleton>()), ("rightSkeleton", right.GetComponent<OVRSkeleton>()));

            MainMenu menu = BuildMenu(app.transform);
            var main = app.AddComponent<GuitarARApp>();
            Assign(main, ("hands", hands), ("metaHands", metaHands), ("stage", stage), ("modes", modes),
                ("menu", menu), ("head", rig.centerEyeAnchor));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        static void ConfigureRig(OVRCameraRig rig)
        {
            var manager = rig.GetComponent<OVRManager>();
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            manager.isInsightPassthroughEnabled = true;
            EditorUtility.SetDirty(manager);

            var passthrough = new GameObject("Passthrough").AddComponent<OVRPassthroughLayer>();
            passthrough.transform.SetParent(rig.transform, false);

            foreach (Camera camera in rig.GetComponentsInChildren<Camera>(true))
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 50f;
            }

            // The player stands or sits still with a guitar, so nothing should ever move them.
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name == "Locomotor" || t.name.Contains("Locomotion")) t.gameObject.SetActive(false);

            // Passthrough already shows the real hands. Drawing virtual ones on top would hide the frets.
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("OVRHandVisual", StringComparison.Ordinal)) t.gameObject.SetActive(false);
        }

        /// <summary>
        /// Adds a bare hand reader of our own, so that the giant hands don't depend on how the
        /// Interaction SDK arranges its rig. The skeleton follows the hand in tracking space.
        /// </summary>
        static OVRHand MakeHandReader(OVRCameraRig rig, OVRHand.Hand side, OVRSkeleton.SkeletonType type)
        {
            var go = new GameObject("Guitar AR " + side);
            go.transform.SetParent(rig.trackingSpace, false);
            var hand = go.AddComponent<OVRHand>();
            hand.m_showState = OVRInput.InputDeviceShowState.Always;
            var so = new SerializedObject(hand);
            so.FindProperty("HandType").intValue = (int)side;
            so.ApplyModifiedPropertiesWithoutUndo();

            so = new SerializedObject(go.AddComponent<OVRSkeleton>());
            so.FindProperty("_skeletonType").intValue = (int)type;
            so.FindProperty("_updateRootPose").boolValue = true;
            so.FindProperty("_updateRootScale").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            return hand;
        }

        static Material GetHandMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
            if (material != null) return material;
            material = new Material(Shader.Find("Guitar AR/Giant Hand"));
            AssetDatabase.CreateAsset(material, HandMaterialPath);
            return material;
        }

        static void BuildTrackingCheckPrefab()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TrackingCheckPrefab));
            AssetDatabase.Refresh();
            var root = new GameObject("TrackingCheck");
            var mode = root.AddComponent<TrackingCheckMode>();
            RectTransform canvas = MakeCanvas("Panel", root.transform, new Vector2(1000, 640), 0.8f);
            TMP_Text text = MakeText(canvas, "Text", 44, TextAlignmentOptions.Center);
            Stretch(text.rectTransform, 40);
            var so = new SerializedObject(mode);
            so.FindProperty("displayName").stringValue = "Tracking check";
            so.FindProperty("menuOrder").intValue = 900;
            so.FindProperty("exclusive").boolValue = true;
            so.FindProperty("panel").objectReferenceValue = text;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, TrackingCheckPrefab);
            Object.DestroyImmediate(root);
        }

        static MainMenu BuildMenu(Transform parent)
        {
            RectTransform canvas = MakeCanvas("Main Menu", parent, new Vector2(620, 640), 0.31f);
            var menu = canvas.gameObject.AddComponent<MainMenu>();
            var layout = canvas.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(28, 28, 24, 24);
            layout.spacing = 16;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = layout.childControlWidth = true;

            TMP_Text status = MakeText(canvas, "Status", 34, TextAlignmentOptions.Center);
            status.gameObject.AddComponent<LayoutElement>().preferredHeight = 56;

            Button view = MakeButton(MakeRow(canvas), "View: mirror");
            RectTransform size = MakeRow(canvas);
            Button smaller = MakeButton(size, "Smaller"), bigger = MakeButton(size, "Bigger");
            RectTransform depth = MakeRow(canvas);
            Button closer = MakeButton(depth, "Closer"), farther = MakeButton(depth, "Farther");
            Button recentre = MakeButton(MakeRow(canvas), "Re-centre");

            var list = new GameObject("Modes", typeof(RectTransform), typeof(GridLayoutGroup));
            list.transform.SetParent(canvas, false);
            var grid = list.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(274, 76);
            grid.spacing = new Vector2(16, 16);

            Button template = MakeButton(canvas, "Mode");
            template.name = "Mode Button Template";
            template.gameObject.SetActive(false);

            Assign(menu, ("buttonTemplate", template), ("modeList", list.GetComponent<RectTransform>()), ("status", status),
                ("viewButton", view), ("biggerButton", bigger), ("smallerButton", smaller),
                ("closerButton", closer), ("fartherButton", farther), ("recentreButton", recentre));

            // Poke for Quest, and pointing with a pinch for either device.
            QuickActionsAPI.AddPokeCanvasInteraction(canvas.gameObject);
            QuickActionsAPI.AddRayCanvasInteraction(canvas.gameObject);
            return menu;
        }

        static RectTransform MakeCanvas(string name, Transform parent, Vector2 pixels, float widthMetres)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = pixels;
            rect.localScale = Vector3.one * (widthMetres / pixels.x);
            var image = new GameObject("Background", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            image.transform.SetParent(rect, false);
            image.GetComponent<LayoutElement>().ignoreLayout = true;
            image.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.11f, 0.94f);
            Stretch(image.GetComponent<RectTransform>(), 0);
            return rect;
        }

        static RectTransform MakeRow(Transform parent)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var row = go.GetComponent<HorizontalLayoutGroup>();
            row.spacing = 16;
            row.childControlHeight = row.childControlWidth = true;
            go.GetComponent<LayoutElement>().preferredHeight = 76;
            return go.GetComponent<RectTransform>();
        }

        static Button MakeButton(Transform parent, string label)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.20f, 0.22f, 0.28f);
            TMP_Text text = MakeText(go.transform, "Label", 32, TextAlignmentOptions.Center);
            text.text = label;
            Stretch(text.rectTransform, 6);
            return go.GetComponent<Button>();
        }

        static TMP_Text MakeText(Transform parent, string name, float size, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        static void Stretch(RectTransform rect, float margin)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * margin;
            rect.offsetMax = Vector2.one * -margin;
        }

        static void Assign(Object target, params (string field, Object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in values)
            {
                if (value == null) throw new InvalidOperationException($"{target.GetType().Name}.{field} has nothing to refer to");
                so.FindProperty(field).objectReferenceValue = value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Guitar AR/3. Build APK")]
        public static void BuildApk()
        {
            Directory.CreateDirectory("Builds");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Build {report.summary.result} with {report.summary.totalErrors} errors");
            Debug.Log($"GUITAR_AR_BUILD_OK {report.summary.totalSize / 1048576} MB at {ApkPath}");
        }

        /// <summary>Command line entry point.</summary>
        public static void SetUpEverything()
        {
            ApplySettings();
            BuildScene();
            Debug.Log("GUITAR_AR_SETUP_OK");
        }
    }
}
