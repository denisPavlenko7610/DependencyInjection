using System;
using System.Collections.Generic;
using System.IO;
using RD.DependencyInjection;
using RD.DependencyInjection.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

namespace RD.RepoTools
{
	/// <summary>
	/// Captures the DI Scopes window and the LifetimeScope inspector from the running demo into AssetStore/Captures.
	/// Run from the menu, or headless-ish: Unity.exe -projectPath . -executeMethod RD.RepoTools.MediaCapture.RunAndExit
	/// </summary>
	[InitializeOnLoad]
	internal static class MediaCapture
	{
		private const string ActiveKey = "RD.MediaCapture.Active";
		private const string ExitKey = "RD.MediaCapture.Exit";
		private const string ScenePath = "Assets/RD/DependencyInjection/Demo/DependencyInjectionExample.unity";
		private const double WarmupSeconds = 2.0;
		private const double StepSeconds = 1.6;
		private const double TimeoutSeconds = 90.0;

		private static readonly List<(string File, Func<EditorWindow> Prepare)> Shots = new();
		private static double _phaseStart;
		private static double _started;
		private static int _step = -1;
		private static EditorWindow _current;

		static MediaCapture()
		{
			if (SessionState.GetBool(ActiveKey, false))
			{
				EditorApplication.update += Update;
			}
		}

		[MenuItem("Tools/RD/Capture Inspector Media")]
		private static void Run() => Start(false);

		public static void RunAndExit() => Start(true);

		private static void Start(bool exit)
		{
			SessionState.SetBool(ActiveKey, true);
			SessionState.SetBool(ExitKey, exit);
			EditorSceneManager.OpenScene(ScenePath);
			EditorApplication.update -= Update;
			EditorApplication.update += Update;
			EditorApplication.EnterPlaymode();
		}

		private static void Update()
		{
			double now = EditorApplication.timeSinceStartup;
			if (_started == 0)
			{
				_started = now;
			}
			if (now - _started > TimeoutSeconds)
			{
				Finish("timeout");
				return;
			}
			if (!EditorApplication.isPlaying || EditorApplication.isCompiling)
			{
				_phaseStart = now;
				return;
			}
			if (_step < 0)
			{
				if (now - _phaseStart < WarmupSeconds)
				{
					return;
				}
				EditorApplication.isPaused = true;
				BuildShots();
				_step = 0;
				_current = Shots[0].Prepare();
				_phaseStart = now;
				return;
			}
			if (now - _phaseStart < StepSeconds)
			{
				_current?.Repaint();
				return;
			}

			Save(_current, Shots[_step].File);
			_current?.Close();
			_step++;
			if (_step >= Shots.Count)
			{
				Finish(null);
				return;
			}
			_current = Shots[_step].Prepare();
			_phaseStart = now;
		}

		private static void BuildShots()
		{
			Shots.Clear();
			Shots.Add(("scopes_player.png", () => Scopes("PlayerLifetimeScope", "PlayerMotion")));
			Shots.Add(("scopes_application.png", () => Scopes("ApplicationLifetimeScope", "DemoClock")));
			Shots.Add(("scopes_scene.png", () => Scopes("SceneLifetimeScope", "DemoSceneLoop")));
			Shots.Add(("inspector_scene_scope.png", () => Inspector("SceneLifetimeScope")));
		}

		private static EditorWindow Scopes(string scope, string registration)
		{
			ScopeWindow window = ScriptableObject.CreateInstance<ScopeWindow>();
			window.titleContent = new GUIContent("DI Scopes");
			window.ShowUtility();
			window.position = new Rect(80, 80, 1180, 720);
			window.Focus();
			window.rootVisualElement.schedule.Execute(() =>
			{
				if (!window.RevealByName(scope, registration))
				{
					Debug.LogWarning($"[MediaCapture] Scope '{scope}' not found.");
				}
			}).ExecuteLater(200);
			return window;
		}

		private static EditorWindow Inspector(string objectName)
		{
			GameObject target = GameObject.Find(objectName);
			Selection.activeGameObject = target;
			Type type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
			EditorWindow window = (EditorWindow)ScriptableObject.CreateInstance(type);
			window.ShowUtility();
			window.position = new Rect(80, 80, 460, 520);
			window.Focus();
			return window;
		}

		private static void Save(EditorWindow window, string file)
		{
			if (window == null)
			{
				return;
			}
			float scale = EditorGUIUtility.pixelsPerPoint;
			Rect rect = window.position;
			int width = Mathf.RoundToInt(rect.width * scale);
			int height = Mathf.RoundToInt(rect.height * scale);
			Color[] pixels = InternalEditorUtility.ReadScreenPixel(rect.position * scale, width, height);
			Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, false);
			texture.SetPixels(pixels);
			texture.Apply();
			string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AssetStore", "Captures"));
			Directory.CreateDirectory(directory);
			File.WriteAllBytes(Path.Combine(directory, file), texture.EncodeToPNG());
			UnityEngine.Object.DestroyImmediate(texture);
			Debug.Log($"[MediaCapture] Saved {file} ({width}x{height}, scale {scale}).");
		}

		private static void Finish(string error)
		{
			EditorApplication.update -= Update;
			SessionState.SetBool(ActiveKey, false);
			bool exit = SessionState.GetBool(ExitKey, false);
			_step = -1;
			_started = 0;
			if (error != null)
			{
				Debug.LogError($"[MediaCapture] Failed: {error}");
			}
			Debug.Log("[MediaCapture] Done.");
			EditorApplication.isPlaying = false;
			if (exit)
			{
				EditorApplication.delayCall += () => EditorApplication.Exit(error == null ? 0 : 1);
			}
		}
	}
}
