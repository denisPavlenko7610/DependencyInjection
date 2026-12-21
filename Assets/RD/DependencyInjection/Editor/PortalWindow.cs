using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace RD.DependencyInjection.Editor
{
	/// <summary>
	/// Welcome portal: shown once per Editor session until the user ticks "Don't show this again".
	/// Always available from Window → RD → DI Portal.
	/// </summary>
	[InitializeOnLoad]
	internal sealed class PortalWindow : EditorWindow
	{
		private const string MenuPath = "Window/RD/DI Portal";
		private const string HideKey = "RD.DependencyInjection.Portal.Hide";
		private const string ShownKey = "RD.DependencyInjection.Portal.Shown";
		private const string StyleFile = "PortalWindow.uss";
		private const string SceneFile = "Demo/DependencyInjectionExample.unity";
		private const string QuickStart =
			"public sealed class GameScope : LifetimeScope\n" +
			"{\n" +
			"    protected override void Configure(ContainerBuilder builder)\n" +
			"    {\n" +
			"        builder.Register<IScoreService, ScoreService>(Lifetime.Singleton);\n" +
			"        builder.RegisterComponentInHierarchy<HudView>();\n" +
			"        builder.RegisterEntryPoint<GameLoop>();\n" +
			"    }\n" +
			"}";

		private Texture2D _gradient;

		static PortalWindow()
		{
			EditorApplication.delayCall += ShowOnStartup;
		}

		[MenuItem(MenuPath, false, 0)]
		internal static void Open()
		{
			PortalWindow window = GetWindow<PortalWindow>(true, "RD DI", true);
			window.minSize = new Vector2(760, 560);
			if (window.position.width < 900f)
			{
				Rect main = EditorGUIUtility.GetMainWindowPosition();
				Vector2 size = new Vector2(940f, 720f);
				window.position = new Rect(main.center - size / 2f, size);
			}
		}

		private static void ShowOnStartup()
		{
			if (Application.isBatchMode || EditorPrefs.GetBool(HideKey, false) || SessionState.GetBool(ShownKey, false)
				|| EditorApplication.isPlayingOrWillChangePlaymode)
			{
				return;
			}
			SessionState.SetBool(ShownKey, true);
			Open();
		}

		private void OnDisable()
		{
			if (_gradient != null)
			{
				DestroyImmediate(_gradient);
			}
		}

		private void CreateGUI()
		{
			VisualElement root = rootVisualElement;
			string folder = PackageFolder();
			StyleSheet style = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.Combine(folder, "Editor", StyleFile).Replace('\\', '/'));
			if (style != null)
			{
				root.styleSheets.Add(style);
			}
			root.AddToClassList("portal");

			VisualElement hero = Box("portal-hero");
			_gradient = Gradient();
			hero.style.backgroundImage = new StyleBackground(_gradient);
			VisualElement brand = Box("portal-brand");
			brand.Add(Text("DI", "portal-badge"));
			VisualElement names = Box("portal-names");
			names.Add(Text("RD DI", "portal-title"));
			names.Add(Text("Scoped dependency injection for Unity 6", "portal-tagline"));
			brand.Add(names);
			hero.Add(brand);
			hero.Add(Text(
				"Plain C# services with constructor injection, scene and prefab scopes, entry points, " +
				"precise diagnostics and a live scope inspector. Full source, no dependencies.", "portal-intro"));
			VisualElement chips = Box("portal-chips");
			foreach (string chip in new[] { $"Version {Version(folder)}", "Unity 6+", "IL2CPP ready", "Full source" })
			{
				chips.Add(Text(chip, "portal-chip"));
			}
			hero.Add(chips);
			root.Add(hero);

			ScrollView body = new ScrollView(ScrollViewMode.Vertical);
			body.AddToClassList("portal-body");
			root.Add(body);
			VisualElement grid = Box("portal-grid");
			string scene = Path.Combine(folder, SceneFile).Replace('\\', '/');
			bool hasScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) != null;
			grid.Add(Tile("▶", "Open the showcase", "Why RD DI, a quick start, a feature comparison, a live scope tree, diagnostics and a live benchmark.",
				hasScene ? "Open and play" : "Demo folder removed", hasScene ? () => OpenShowcase(scene, true) : null, true));
			grid.Add(Tile("◈", "Inspect live scopes", "Tree of active containers, registrations, cached instances and the provider of every dependency.",
				"Open DI Scopes", () => EditorApplication.ExecuteMenuItem("Window/RD/Dependency Injection")));
			grid.Add(Tile("≡", "Read the guide", "Registration, lifetimes, ownership, Unity integration, diagnostics, AOT notes and migration from VContainer.",
				"Open README", () => OpenAsset(Path.Combine(folder, "README.md"))));
			grid.Add(Tile("✓", "Release notes", "What changed in each version.", "Open CHANGELOG",
				() => OpenAsset(Path.Combine(folder, "CHANGELOG.md"))));
			body.Add(grid);

			VisualElement quick = Box("portal-card", "portal-quick");
			VisualElement quickHeader = Box("portal-row");
			quickHeader.Add(Text("QUICK START", "portal-card-title"));
			quickHeader.Add(Box("portal-flex"));
			Button copy = new Button { text = "Copy" };
			copy.clicked += () =>
			{
				EditorGUIUtility.systemCopyBuffer = QuickStart;
				copy.text = "Copied";
				copy.schedule.Execute(() => copy.text = "Copy").ExecuteLater(1500);
			};
			copy.AddToClassList("portal-button");
			quickHeader.Add(copy);
			quick.Add(quickHeader);
			quick.Add(Text(QuickStart, "portal-code"));
			body.Add(quick);

			VisualElement footer = Box("portal-footer");
			Toggle hide = new Toggle("Don't show this again") { value = EditorPrefs.GetBool(HideKey, false) };
			hide.AddToClassList("portal-toggle");
			hide.RegisterValueChangedCallback(change => EditorPrefs.SetBool(HideKey, change.newValue));
			footer.Add(hide);
			footer.Add(Box("portal-flex"));
			footer.Add(Text("Reopen any time: Window → RD → DI Portal", "portal-hint"));
			root.Add(footer);
		}

		private static VisualElement Tile(string glyph, string title, string text, string action, Action onClick, bool primary = false)
		{
			VisualElement tile = Box("portal-card", "portal-tile");
			VisualElement header = Box("portal-row");
			header.Add(Text(glyph, "portal-glyph"));
			header.Add(Text(title, "portal-tile-title"));
			tile.Add(header);
			tile.Add(Text(text, "portal-tile-text"));
			tile.Add(Box("portal-flex"));
			Button button = new Button(onClick) { text = action };
			button.AddToClassList("portal-button");
			button.EnableInClassList("portal-button--primary", primary);
			button.SetEnabled(onClick != null);
			tile.Add(button);
			return tile;
		}

		private static void OpenShowcase(string scene, bool play)
		{
			if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
			{
				return;
			}
			EditorSceneManager.OpenScene(scene);
			if (play)
			{
				EditorApplication.EnterPlaymode();
			}
		}

		private static void OpenAsset(string path)
		{
			UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path.Replace('\\', '/'));
			if (asset != null)
			{
				AssetDatabase.OpenAsset(asset);
				EditorGUIUtility.PingObject(asset);
			}
		}

		private string PackageFolder()
		{
			string script = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
			return Path.GetDirectoryName(Path.GetDirectoryName(script))?.Replace('\\', '/') ?? "Assets/RD/DependencyInjection";
		}

		private static string Version(string folder)
		{
			string path = Path.Combine(folder, "CHANGELOG.md");
			if (!File.Exists(path))
			{
				return "1.0.0";
			}
			foreach (string line in File.ReadLines(path))
			{
				if (line.StartsWith("## ", StringComparison.Ordinal))
				{
					return line.Substring(3).Trim();
				}
			}
			return "1.0.0";
		}

		private static Texture2D Gradient()
		{
			const int width = 64;
			const int height = 16;
			Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
			{
				wrapMode = TextureWrapMode.Clamp,
				hideFlags = HideFlags.HideAndDontSave,
			};
			Color left = new Color(0.75f, 0.33f, 0.2f);
			Color right = new Color(0.36f, 0.14f, 0.42f);
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					texture.SetPixel(x, y, Color.Lerp(left, right, (x + (height - y) * 0.6f) / (width + height * 0.6f)));
				}
			}
			texture.Apply();
			return texture;
		}

		private static VisualElement Box(params string[] classes)
		{
			VisualElement element = new VisualElement();
			foreach (string name in classes)
			{
				element.AddToClassList(name);
			}
			return element;
		}

		private static Label Text(string text, params string[] classes)
		{
			Label label = new Label(text);
			foreach (string name in classes)
			{
				label.AddToClassList(name);
			}
			return label;
		}
	}
}
