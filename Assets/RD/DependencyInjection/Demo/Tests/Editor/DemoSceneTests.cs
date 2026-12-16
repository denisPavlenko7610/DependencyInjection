using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace RD.DependencyInjection.Demo.Tests
{
	public sealed class DemoSceneTests
	{
		private const string SceneGuid = "6a70662cb01febc4ca4dbfc87c5db17f";
		private const string PlayerScopeName = "PlayerLifetimeScope";
		private const int FramesToRun = 4;
		private const int PlaySessions = 2;

		[UnityTest]
		public IEnumerator SceneBuildsAndDisposesScopesAcrossPlaySessions()
		{
			string path = AssetDatabase.GUIDToAssetPath(SceneGuid);
			Assert.That(path, Is.Not.Empty);
			EditorSceneManager.OpenScene(path);
			for (int session = 0; session < PlaySessions; session++)
			{
				yield return new EnterPlayMode();
				for (int frame = 0; frame < FramesToRun; frame++)
				{
					yield return null;
				}
				DemoSceneScope owner = Object.FindAnyObjectByType<DemoSceneScope>();
				Assert.That(owner != null, Is.True);
				Container scope = owner.Container;
				StringAssert.Contains(PlayerScopeName, Container.CaptureActiveScopes());
				yield return new ExitPlayMode();
				Assert.That(scope.IsDisposed, Is.True);
				StringAssert.DoesNotContain(PlayerScopeName, Container.CaptureActiveScopes());
			}
		}
	}
}
