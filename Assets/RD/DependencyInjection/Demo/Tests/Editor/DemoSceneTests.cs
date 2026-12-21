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
		private const int FramesToRun = 6;
		private const int PlaySessions = 2;

		[UnityTest]
		public IEnumerator ShowcaseBuildsVisitsEveryPageAndDisposesAcrossPlaySessions()
		{
			string path = AssetDatabase.GUIDToAssetPath(SceneGuid);
			Assert.That(path, Is.Not.Empty);
			EditorSceneManager.OpenScene(path);
			for (int session = 0; session < PlaySessions; session++)
			{
				yield return new EnterPlayMode();
				ShowcaseScope owner = Object.FindAnyObjectByType<ShowcaseScope>();
				Assert.That(owner != null, Is.True);
				ShowcaseController controller = owner.GetComponent<ShowcaseController>();
				for (int frame = 0; frame < FramesToRun && controller.PageCount == 0; frame++)
				{
					yield return null;
				}
				Assert.That(controller.PageCount, Is.EqualTo(6));
				for (int page = 0; page < controller.PageCount; page++)
				{
					controller.ShowPage(page);
					for (int frame = 0; frame < FramesToRun; frame++)
					{
						yield return null;
					}
				}
				LogAssert.NoUnexpectedReceived();
				Container scope = owner.Container;
				StringAssert.Contains("Application", Container.CaptureActiveScopes());
				yield return new ExitPlayMode();
				Assert.That(scope.IsDisposed, Is.True);
				StringAssert.DoesNotContain("Application", Container.CaptureActiveScopes());
			}
		}
	}
}
