using UnityEditor;
using UnityEngine;

namespace RD.DependencyInjection.Editor
{
	internal static class ProjectSettingsMenu
	{
		private const string Folder = "Assets/Resources";

		[MenuItem("Window/RD/DI Project Settings")]
		private static void Select()
		{
			DependencyInjectionSettings settings =
				Resources.Load<DependencyInjectionSettings>(DependencyInjectionSettings.ResourceName);
			if (settings == null)
			{
				if (!AssetDatabase.IsValidFolder(Folder))
				{
					AssetDatabase.CreateFolder("Assets", "Resources");
				}
				settings = ScriptableObject.CreateInstance<DependencyInjectionSettings>();
				AssetDatabase.CreateAsset(settings, $"{Folder}/{DependencyInjectionSettings.ResourceName}.asset");
				AssetDatabase.SaveAssets();
			}
			Selection.activeObject = settings;
			EditorGUIUtility.PingObject(settings);
		}
	}
}
