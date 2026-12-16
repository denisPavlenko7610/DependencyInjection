using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RD.DependencyInjection.Tests
{
	public sealed class UnityScopeTests
	{
		private const string RootName = "DI test application";
		private const string SceneName = "DI test additive scene";
		private const string ViewName = "DI test view";
		private const string FailingViewName = "DI failing view";
		private const float TestTimeout = 2f;

		[UnityTest]
		public IEnumerator ComponentsAreInjectedBeforeActivationAndDisposedByTheirDeclaredOwner()
		{
			GameObject root = new GameObject(RootName);
			GameObject source = new GameObject(ViewName);
			source.SetActive(false);
			Token token = new Token();
			InjectionProbe prefab = source.AddComponent<InjectionProbe>();
			LifetimeScope bootstrap = root.AddComponent<LifetimeScope>();
			LifetimeScope scope = bootstrap.CreateChild(b =>
			{
				b.RegisterInstance(token);
				b.RegisterComponentInNewPrefab(prefab, Lifetime.Scoped, root.transform).AsSelf();
			});
			InjectionProbe owned = scope.Container.Resolve<InjectionProbe>();
			Assert.That(owned.Value, Is.SameAs(token));
			Assert.That(owned.gameObject.activeSelf, Is.False);
			owned.gameObject.SetActive(true);
			Assert.That(owned.AwakeValue, Is.SameAs(token));
			Assert.That(owned.EnableValue, Is.SameAs(token));

			GameObject nestedParent = new GameObject(ViewName);
			nestedParent.SetActive(false);
			InjectionProbe copy = scope.Container.Instantiate(prefab, nestedParent.transform);
			copy.gameObject.SetActive(true);
			Assert.That(copy.AwakeValue, Is.Null);
			nestedParent.SetActive(true);
			Assert.That(copy.EnableValue, Is.SameAs(token));
			yield return null;
			Assert.That(copy.StartValue, Is.SameAs(token));

			scope.Close();
			yield return null;
			Assert.That(owned == null, Is.True);
			Assert.That(copy == null || prefab == null, Is.False);
			Object.Destroy(root);
			Object.Destroy(source);
			Object.Destroy(nestedParent);
		}

		[UnityTest]
		public IEnumerator ExplicitAdditiveSceneScopeInheritsAndUnloadsIndependently()
		{
			GameObject root = new GameObject(RootName);
			LifetimeScope bootstrap = root.AddComponent<LifetimeScope>();
			Token token = new Token();
			LifetimeScope application = bootstrap.CreateChild(b => b.RegisterInstance(token));
			Scene additive = SceneManager.CreateScene(SceneName);
			GameObject sceneRoot = new GameObject(SceneName);
			sceneRoot.SetActive(false);
			SceneManager.MoveGameObjectToScene(sceneRoot, additive);
			LifetimeScope lifetime = sceneRoot.AddComponent<LifetimeScope>();
			InjectionProbe view = sceneRoot.AddComponent<InjectionProbe>();
			LifetimeScope nested = CreateNestedScope(sceneRoot.transform);
			Container scene = lifetime.Build(application, b =>
			{
				b.RegisterComponentInHierarchy<InjectionProbe>();
				b.RegisterComponentOnNewGameObject<OtherProbe>(Lifetime.Scoped, parent: sceneRoot.transform);
			});
			sceneRoot.SetActive(true);
			Assert.That(scene.Resolve<InjectionProbe>(), Is.SameAs(view));
			Assert.That(view.AwakeValue, Is.SameAs(token));
			OtherProbe created = scene.Resolve<OtherProbe>();
			Assert.That(created.Value, Is.SameAs(token));
			nested.Build(lifetime);
			nested.gameObject.SetActive(true);
			Assert.That(nested.GetComponent<InjectionProbe>().Value, Is.Null);
			scene.InjectGameObject(created.gameObject);
			Assert.That(created.Injections, Is.EqualTo(1));

			yield return SceneManager.UnloadSceneAsync(additive);
			Assert.That(scene.IsDisposed && created == null, Is.True);
			Assert.That(application.Container.Resolve<Token>(), Is.SameAs(token));
			Object.Destroy(root);
		}

		[UnityTest]
		public IEnumerator PrefabChildBuildsBeforeActivationAndDisposesWithItsOwner()
		{
			GameObject root = new GameObject(RootName);
			LifetimeScope owner = root.AddComponent<LifetimeScope>();
			Token token = new Token();
			LifetimeScope application = owner.CreateChild(b => b.RegisterInstance(token));

			GameObject source = new GameObject(ViewName);
			source.SetActive(false);
			LifetimeScope prefab = source.AddComponent<LifetimeScope>();
			prefab.gameObject.AddComponent<InjectionProbe>();
			LifetimeScope instance = application.CreateChildFromPrefab(prefab, configure: b =>
				b.RegisterComponentInHierarchy<InjectionProbe>());
			Container child = instance.Container;
			Assert.That(instance.gameObject.activeSelf, Is.False);
			instance.gameObject.SetActive(true);
			Assert.That(child.Resolve<InjectionProbe>().AwakeValue, Is.SameAs(token));
			Object.Destroy(instance.gameObject);
			yield return null;
			Assert.That(child.IsDisposed, Is.True);
			Assert.That(application.Container.Resolve<Token>(), Is.SameAs(token));
			Object.Destroy(source);
			Object.Destroy(root);
		}

		[UnityTest]
		public IEnumerator EntryPointsTickAndCanCloseTheirScopeDuringDispatch()
		{
			GameObject root = new GameObject(RootName);
			LifetimeScope bootstrap = root.AddComponent<LifetimeScope>();
			TickRecord record = new TickRecord();
			LifetimeScope scope = bootstrap.CreateChild(b =>
			{
				b.RegisterInstance(record);
				b.RegisterEntryPoint<TickEntry>();
			});
			Assert.That(record.Initializations, Is.EqualTo(1));
			float start = Time.realtimeSinceStartup;
			while ((record.Late == 0 || record.Fixed == 0) && Time.realtimeSinceStartup - start < TestTimeout)
			{
				yield return null;
			}
			Assert.That(record.Starts, Is.EqualTo(1));
			Assert.That(record.Fixed, Is.Positive);
			Assert.That(record.Late, Is.Positive);
			record.OnTick = scope.Close;
			yield return null;
			yield return null;
			Assert.That(record.Disposals, Is.EqualTo(1));
			int closedTicks = record.Ticks;
			yield return null;
			Assert.That(record.Ticks, Is.EqualTo(closedTicks));
			Object.Destroy(root);
		}

		[UnityTest]
		public IEnumerator FailedInjectionDestroysNewOwnedGameObject()
		{
			GameObject root = new GameObject(RootName);
			LifetimeScope bootstrap = root.AddComponent<LifetimeScope>();
			LifetimeScope scope = bootstrap.CreateChild(b =>
				b.RegisterComponentOnNewGameObject<InjectionProbe>(
					Lifetime.Scoped, FailingViewName, root.transform));
			Assert.Throws<InvalidOperationException>(() => scope.Container.Resolve<InjectionProbe>());
			yield return null;
			Assert.That(root.transform.Find(FailingViewName), Is.Null);
			Object.Destroy(root);
		}

		private static LifetimeScope CreateNestedScope(Transform parent)
		{
			GameObject nested = new GameObject(ViewName);
			nested.SetActive(false);
			nested.transform.SetParent(parent, false);
			LifetimeScope scope = nested.AddComponent<LifetimeScope>();
			nested.AddComponent<InjectionProbe>();
			return scope;
		}

		public sealed class Token { }

		public sealed class InjectionProbe : MonoBehaviour
		{
			public Token Value { get; private set; }
			public Token AwakeValue { get; private set; }
			public Token EnableValue { get; private set; }
			public Token StartValue { get; private set; }

			[Inject]
			private void Construct(Token token) => Value = token;

			private void Awake() => AwakeValue = Value;
			private void OnEnable() => EnableValue = Value;
			private void Start() => StartValue = Value;
		}

		public sealed class OtherProbe : MonoBehaviour
		{
			public Token Value { get; private set; }
			public int Injections { get; private set; }

			[Inject]
			private void Construct(Token token)
			{
				Value = token;
				Injections++;
			}
		}

		public sealed class TickRecord
		{
			public int Initializations;
			public int Starts;
			public int Ticks;
			public int Fixed;
			public int Late;
			public int Disposals;
			public Action OnTick;
		}

		public sealed class TickEntry : IInitializable, IStartable, ITickable, IFixedTickable, ILateTickable, IDisposable
		{
			private readonly TickRecord _record;
			public TickEntry(TickRecord record) => _record = record;
			public void Initialize() => _record.Initializations++;
			public void Start() => _record.Starts++;

			public void Tick()
			{
				_record.Ticks++;
				_record.OnTick?.Invoke();
			}

			public void FixedTick() => _record.Fixed++;
			public void LateTick() => _record.Late++;
			public void Dispose() => _record.Disposals++;
		}
	}
}
