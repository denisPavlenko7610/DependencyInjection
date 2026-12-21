using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace RD.RepoTools
{
	/// <summary>
	/// Regenerates the RD DI showcase scene and its PanelSettings from code, so the shipped demo never references assets
	/// outside the package. Run from Tools/RD/Showcase/Rebuild Scene or with -executeMethod.
	/// </summary>
	public static class ShowcaseSceneBuilder
	{
		private const string Folder = "Assets/RD/DependencyInjection/Demo/Showcase";
		private const string ScenePath = "Assets/RD/DependencyInjection/Demo/DependencyInjectionExample.unity";
		private const string PanelSettingsPath = Folder + "/ShowcasePanelSettings.asset";
		private const string ThemePath = Folder + "/ShowcaseTheme.tss";
		private const string StyleSheetPath = Folder + "/Showcase.uss";
		private const string ControllerType = "RD.DependencyInjection.Demo.ShowcaseController, RD.DependencyInjection.Demo";
		private const string ScopeType = "RD.DependencyInjection.Demo.ShowcaseScope, RD.DependencyInjection.Demo";

		[MenuItem("Tools/RD/Showcase/Rebuild Scene")]
		public static void Build()
		{
			AssetDatabase.Refresh();
			ThemeStyleSheet theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath)
				?? throw new InvalidOperationException("Missing " + ThemePath);
			Type controllerType = Type.GetType(ControllerType) ?? throw new InvalidOperationException("ShowcaseController is not compiled.");
			Type scopeType = Type.GetType(ScopeType) ?? throw new InvalidOperationException("ShowcaseScope is not compiled.");

			PanelSettings panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
			if (panel == null)
			{
				panel = ScriptableObject.CreateInstance<PanelSettings>();
				AssetDatabase.CreateAsset(panel, PanelSettingsPath);
			}
			panel.themeStyleSheet = theme;
			panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
			panel.referenceResolution = new Vector2Int(1920, 1080);
			panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
			panel.match = 0.5f;
			EditorUtility.SetDirty(panel);
			AssetDatabase.SaveAssets();

			Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
			StyleSheet styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(StyleSheetPath)
				?? throw new InvalidOperationException("Missing " + StyleSheetPath);

			GameObject cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
			Camera camera = cameraObject.AddComponent<Camera>();
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.backgroundColor = new Color(0.059f, 0.071f, 0.133f);

			GameObject showcase = new GameObject("ShowcaseScope");
			UIDocument document = showcase.AddComponent<UIDocument>();
			document.panelSettings = panel;
			Component controller = showcase.AddComponent(controllerType);
			SerializedObject serializedController = new SerializedObject(controller);
			serializedController.FindProperty("_document").objectReferenceValue = document;
			serializedController.FindProperty("_styleSheet").objectReferenceValue = styleSheet;
			serializedController.ApplyModifiedPropertiesWithoutUndo();

			Component scope = showcase.AddComponent(scopeType);
			SerializedObject serializedScope = new SerializedObject(scope);
			serializedScope.FindProperty("_controller").objectReferenceValue = controller;
			serializedScope.ApplyModifiedPropertiesWithoutUndo();

			EditorSceneManager.SaveScene(scene, ScenePath);
			AssetDatabase.SaveAssets();
			Debug.Log("Showcase scene rebuilt: " + ScenePath);
		}

		/// <summary>
		/// Builds a Windows player of the showcase for store media. Run it with -showcase-record or -showcase-capture,
		/// see RD.RepoTools.ShowcaseDirector.
		/// </summary>
		[MenuItem("Tools/RD/Showcase/Build Capture Player")]
		public static void BuildCapturePlayer()
		{
			BuildPlayerOptions options = new BuildPlayerOptions
			{
				scenes = new[] { ScenePath },
				locationPathName = "Build/Showcase/RDDIShowcase.exe",
				target = BuildTarget.StandaloneWindows64,
				options = BuildOptions.None,
			};
			UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
			if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
			{
				throw new InvalidOperationException("Showcase player build failed: " + report.summary.result);
			}
			Debug.Log("Showcase capture player: " + System.IO.Path.GetFullPath(options.locationPathName));
		}
	}
}
