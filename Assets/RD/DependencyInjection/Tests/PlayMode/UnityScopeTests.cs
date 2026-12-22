using System;
using System.Collections;
using System.Reflection;
using System.Threading;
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
			Assert.That(nested.GetComponent<InjectionProbe>().Value, Is.Null);
			nested.Build(lifetime);
			nested.gameObject.SetActive(true);
			Assert.That(nested.GetComponent<InjectionProbe>().Value, Is.SameAs(token));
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

		[UnityTest]
		public IEnumerator ScopeFindsItsParentByTypeAndInjectsItsHierarchy()
		{
			GameObject parentRoot = new GameObject(RootName);
			parentRoot.SetActive(false);
			TokenScope parent = parentRoot.AddComponent<TokenScope>();
			parent.Token = new Token();
			parentRoot.SetActive(true);

			GameObject childRoot = new GameObject(SceneName);
			childRoot.SetActive(false);
			LifetimeScope child = childRoot.AddComponent<LifetimeScope>();
			SetField(child, "_parentType", $"{typeof(TokenScope).FullName}, {typeof(TokenScope).Assembly.GetName().Name}");
			GameObject view = new GameObject(ViewName);
			view.transform.SetParent(childRoot.transform, false);
			InjectionProbe probe = view.AddComponent<InjectionProbe>();
			childRoot.SetActive(true);

			Assert.That(probe.Value, Is.SameAs(parent.Token));
			Assert.That(probe.AwakeValue, Is.SameAs(parent.Token));
			Assert.That(child.Container.Resolve<Token>(), Is.SameAs(parent.Token));
			Object.Destroy(childRoot);
			Object.Destroy(parentRoot);
			yield return null;
		}

		[UnityTest]
		public IEnumerator MissingParentTypeOrFailedHierarchyInjectionLeavesScopeUnbuilt()
		{
			GameObject root = new GameObject(RootName);
			root.SetActive(false);
			LifetimeScope scope = root.AddComponent<LifetimeScope>();
			SetField(scope, "_autoBuild", false);
			SetField(scope, "_parentType", $"{typeof(TokenScope).FullName}, {typeof(TokenScope).Assembly.GetName().Name}");
			root.SetActive(true);
			Assert.That(() => scope.Build(), Throws.InvalidOperationException.With.Message.Contains("is not loaded"));

			SetField(scope, "_parentType", string.Empty);
			new GameObject(ViewName).transform.SetParent(root.transform, false);
			root.transform.GetChild(0).gameObject.AddComponent<InjectionProbe>();
			Assert.Throws<InvalidOperationException>(() => scope.Build());
			Assert.Throws<InvalidOperationException>(() => _ = scope.Container);
			Object.Destroy(root);
			yield return null;
		}

		[UnityTest]
		public IEnumerator HierarchyIsInjectedBeforeEntryPointsInitialize()
		{
			GameObject root = new GameObject(RootName);
			root.SetActive(false);
			LifetimeScope scope = root.AddComponent<LifetimeScope>();
			SetField(scope, "_autoBuild", false);
			InjectionProbe probe = root.AddComponent<InjectionProbe>();
			root.SetActive(true);
			Token token = new Token();
			ProbeRecord record = new ProbeRecord { Probe = probe };

			scope.Build(configure: b =>
			{
				b.RegisterInstance(token);
				b.RegisterInstance(record);
				b.RegisterEntryPoint<ProbeEntry>();
			});

			Assert.That(record.SeenOnInitialize, Is.SameAs(token));
			Object.Destroy(root);
			yield return null;
		}

		[UnityTest]
		public IEnumerator InjectedResolverInstantiatesPrefabsIntoItsScope()
		{
			GameObject root = new GameObject(RootName);
			LifetimeScope bootstrap = root.AddComponent<LifetimeScope>();
			Token token = new Token();
			LifetimeScope scope = bootstrap.CreateChild(b =>
			{
				b.RegisterInstance(token);
				b.Register<Spawner>(Lifetime.Scoped);
			});
			GameObject source = new GameObject(ViewName);
			source.SetActive(false);
			InjectionProbe prefab = source.AddComponent<InjectionProbe>();

			InjectionProbe spawned = scope.Container.Resolve<Spawner>().Spawn(prefab, root.transform);
			Assert.That(spawned.Value, Is.SameAs(token));
			Object.Destroy(root);
			Object.Destroy(source);
			yield return null;
		}

		[UnityTest]
		public IEnumerator AsyncEntryPointStartsAndIsCancelledWhenItsScopeCloses()
		{
			GameObject root = new GameObject(RootName);
			LifetimeScope bootstrap = root.AddComponent<LifetimeScope>();
			TickRecord record = new TickRecord();
			LifetimeScope scope = bootstrap.CreateChild(b =>
			{
				b.RegisterInstance(record);
				b.RegisterEntryPoint<AsyncEntry>();
			});
			float start = Time.realtimeSinceStartup;
			while (record.Ticks < 2 && Time.realtimeSinceStartup - start < TestTimeout)
			{
				yield return null;
			}
			Assert.That(record.Starts, Is.EqualTo(1));
			Assert.That(record.Ticks, Is.GreaterThanOrEqualTo(2));

			scope.Close();
			start = Time.realtimeSinceStartup;
			while (record.Disposals == 0 && Time.realtimeSinceStartup - start < TestTimeout)
			{
				yield return null;
			}
			Assert.That(record.Disposals, Is.EqualTo(1));
			Object.Destroy(root);
		}

		[UnityTest]
		public IEnumerator ProjectScopeParentsEveryScopeWithoutItsOwnParent()
		{
			GameObject source = new GameObject(RootName);
			source.SetActive(false);
			ProjectTokenScope prefab = source.AddComponent<ProjectTokenScope>();
			Type projectScope = typeof(LifetimeScope).Assembly.GetType("RD.DependencyInjection.ProjectScope");
			const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic;
			// Self-active under an inactive holder: stands in for a prefab asset, which never runs Awake itself.
			GameObject holder = new GameObject(SceneName);
			holder.SetActive(false);
			source.transform.SetParent(holder.transform, false);
			source.SetActive(true);
			projectScope.GetField("_prefab", Statics).SetValue(null, prefab);
			projectScope.GetField("_loaded", Statics).SetValue(null, true);
			LifetimeScope project = null;
			try
			{
				GameObject first = new GameObject(ViewName);
				LifetimeScope one = first.AddComponent<LifetimeScope>();
				GameObject second = new GameObject(ViewName);
				LifetimeScope two = second.AddComponent<LifetimeScope>();
				project = (LifetimeScope)projectScope.GetField("_instance", Statics).GetValue(null);

				Assert.That(project, Is.Not.Null.And.Not.SameAs(prefab));
				Assert.That(one.Container.Resolve<Token>(), Is.SameAs(project.Container.Resolve<Token>()));
				Assert.That(two.Container.Resolve<Token>(), Is.SameAs(one.Container.Resolve<Token>()));
				Object.Destroy(first);
				Object.Destroy(second);
			}
			finally
			{
				projectScope.GetMethod("Reset", Statics).Invoke(null, null);
				Object.Destroy(holder);
				if (project != null)
				{
					Object.Destroy(project.gameObject);
				}
			}
			yield return null;
		}

		private static void SetField(LifetimeScope scope, string field, object value) =>
			typeof(LifetimeScope).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(scope, value);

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

		public sealed class ProjectTokenScope : LifetimeScope
		{
			protected override void Configure(ContainerBuilder builder) => builder.Register<Token>(Lifetime.Singleton);
		}

		public sealed class TokenScope : LifetimeScope
		{
			public Token Token;

			protected override void Configure(ContainerBuilder builder)
			{
				if (Token != null)
				{
					builder.RegisterInstance(Token);
				}
			}
		}

		public sealed class ProbeRecord
		{
			public InjectionProbe Probe;
			public Token SeenOnInitialize;
		}

		public sealed class ProbeEntry : IInitializable
		{
			private readonly ProbeRecord _record;
			public ProbeEntry(ProbeRecord record) => _record = record;
			public void Initialize() => _record.SeenOnInitialize = _record.Probe.Value;
		}

		public sealed class Spawner
		{
			private readonly IObjectResolver _resolver;
			public Spawner(IObjectResolver resolver) => _resolver = resolver;
			public InjectionProbe Spawn(InjectionProbe prefab, Transform parent) => _resolver.Instantiate(prefab, parent);
		}

		public sealed class AsyncEntry : IAsyncStartable
		{
			private readonly TickRecord _record;
			public AsyncEntry(TickRecord record) => _record = record;

			public async Awaitable StartAsync(CancellationToken cancellation)
			{
				_record.Starts++;
				try
				{
					while (true)
					{
						await Awaitable.NextFrameAsync(cancellation);
						_record.Ticks++;
					}
				}
				catch (OperationCanceledException)
				{
					_record.Disposals++;
					throw;
				}
			}
		}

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
