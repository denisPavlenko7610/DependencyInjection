using UnityEditor;
using UnityEngine;

namespace RD.DependencyInjection.Editor
{
	internal sealed class ScopeWindow : EditorWindow
	{
		private const string MenuPath = "Window/RD/Dependency Injection";
		private const string WindowTitle = "DI Scopes";
		private string _snapshot = string.Empty;
		private Vector2 _scroll;

		[MenuItem(MenuPath)]
		private static void Open() => GetWindow<ScopeWindow>(WindowTitle);

		private void OnEnable() => Refresh();

		private void OnGUI()
		{
			if (GUILayout.Button("Refresh"))
			{
				Refresh();
			}
			using EditorGUILayout.ScrollViewScope scroll = new EditorGUILayout.ScrollViewScope(_scroll);
			_scroll = scroll.scrollPosition;
			EditorGUILayout.TextArea(_snapshot, GUILayout.ExpandHeight(true));
		}

		private void Refresh() => _snapshot = Container.CaptureActiveScopes();
	}
}
