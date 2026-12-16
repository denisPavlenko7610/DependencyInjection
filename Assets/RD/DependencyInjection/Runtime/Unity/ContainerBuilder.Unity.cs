using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RD.DependencyInjection
{
	public sealed partial class ContainerBuilder
	{
		internal Transform HierarchyRoot { get; set; }

		public RegistrationBuilder RegisterComponent<T>(T component) where T : MonoBehaviour
		{
			CheckUnity();
			if (component == null)
			{
				throw new ArgumentNullException(nameof(component));
			}
			return Add(typeof(T), component.GetType(), Lifetime.Scoped, (scope, _) =>
			{
				scope.Inject(component);
				return component;
			}, component, true).NonLazy();
		}

		public RegistrationBuilder RegisterComponentInHierarchy<T>() where T : MonoBehaviour
		{
			CheckUnity();
			if (HierarchyRoot == null)
			{
				throw new InvalidOperationException("Specify a hierarchy root or scene for component registration.");
			}
			return RegisterComponentInHierarchy<T>(HierarchyRoot);
		}

		public RegistrationBuilder RegisterComponentInHierarchy<T>(Transform root) where T : MonoBehaviour
		{
			CheckUnity();
			if (root == null)
			{
				throw new ArgumentNullException(nameof(root));
			}
			T component = null;
			foreach (T candidate in UnityHierarchy.Components<T>(root))
			{
				SelectUnique(ref component, candidate);
			}
			return RegisterComponent(component ?? throw new InvalidOperationException($"No '{typeof(T)}' in '{root.name}'."));
		}

		public RegistrationBuilder RegisterComponentInHierarchy<T>(Scene scene) where T : MonoBehaviour
		{
			CheckUnity();
			if (!scene.IsValid() || !scene.isLoaded)
			{
				throw new ArgumentException("Component search requires a loaded scene.", nameof(scene));
			}
			T component = null;
			foreach (GameObject root in scene.GetRootGameObjects())
			{
				if (root.transform != HierarchyRoot && root.TryGetComponent(out LifetimeScope _))
				{
					continue;
				}
				foreach (T candidate in UnityHierarchy.Components<T>(root.transform))
				{
					SelectUnique(ref component, candidate);
				}
			}
			return RegisterComponent(component ?? throw new InvalidOperationException($"No '{typeof(T)}' in scene '{scene.name}'."));
		}

		public RegistrationBuilder RegisterComponentInNewPrefab<T>(T prefab, Lifetime lifetime, Transform parent = null)
			where T : MonoBehaviour
		{
			CheckUnity();
			if (prefab == null)
			{
				throw new ArgumentNullException(nameof(prefab));
			}
			return Add(typeof(T), prefab.GetType(), lifetime, (scope, _) =>
				scope.InstantiateComponent(prefab, parent, true), unity: true);
		}

		public RegistrationBuilder RegisterComponentOnNewGameObject<T>(Lifetime lifetime, string name = null,
			Transform parent = null) where T : MonoBehaviour
		{
			CheckUnity();
			if (typeof(T).IsAbstract || typeof(T).ContainsGenericParameters || typeof(LifetimeScope).IsAssignableFrom(typeof(T)))
			{
				throw new ArgumentException($"Invalid component type '{typeof(T)}'.");
			}
			return Add(typeof(T), typeof(T), lifetime,
				(scope, _) => scope.CreateComponent<T>(name, parent), unity: true);
		}

		private void CheckUnity()
		{
			EnsureMutable();
			UnityThread.EnsureMainThread();
		}

		private static void SelectUnique<T>(ref T selected, T candidate) where T : MonoBehaviour
		{
			if (selected != null)
			{
				throw new InvalidOperationException($"Ambiguous component '{typeof(T)}' in the requested hierarchy.");
			}
			selected = candidate;
		}
	}
}
