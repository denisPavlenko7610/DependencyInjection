using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace RD.RepoTools
{
	/// <summary>Play Mode helper: shows every showcase page in turn and saves a Game view capture of each.</summary>
	internal static class ShowcaseShots
	{
		private const string Folder = "AssetStore/Captures/Showcase";
		private const float Settle = 2.5f;
		private const string ControllerType = "RD.DependencyInjection.Demo.ShowcaseController, RD.DependencyInjection.Demo";

		[MenuItem("Tools/RD/Showcase/Capture Pages (Play Mode)")]
		private static void Capture()
		{
			if (!EditorApplication.isPlaying)
			{
				Debug.LogWarning("Enter Play Mode in the showcase scene first.");
				return;
			}
			Type type = Type.GetType(ControllerType);
			MonoBehaviour controller = type != null ? UnityEngine.Object.FindAnyObjectByType(type) as MonoBehaviour : null;
			if (controller == null)
			{
				Debug.LogWarning("No ShowcaseController in the scene.");
				return;
			}
			Directory.CreateDirectory(Folder);
			controller.StartCoroutine(Run(controller, type.GetMethod("ShowPage"), (int)type.GetProperty("PageCount").GetValue(controller)));
		}

		private static IEnumerator Run(MonoBehaviour controller, MethodInfo show, int count)
		{
			for (int page = 0; page < count; page++)
			{
				show.Invoke(controller, new object[] { page });
				yield return new WaitForSecondsRealtime(Settle);
				yield return new WaitForEndOfFrame();
				Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
				File.WriteAllBytes(Path.Combine(Folder, $"page{page + 1}.png"), texture.EncodeToPNG());
				UnityEngine.Object.Destroy(texture);
			}
			Debug.Log($"Showcase pages captured to {Path.GetFullPath(Folder)}");
		}
	}
}
