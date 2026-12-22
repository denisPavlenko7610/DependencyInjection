using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		public void InjectGameObject(GameObject gameObject, bool reinject = false) =>
			InjectGameObject(gameObject, reinject, false);

		internal void InjectGameObject(GameObject gameObject, bool reinject, bool singleton)
		{
			CheckUnity();
			if (gameObject == null)
			{
				throw new ArgumentNullException(nameof(gameObject));
			}
			if (gameObject.TryGetComponent(out LifetimeScope _))
			{
				throw Failure("A LifetimeScope root must be composed by its own scope.");
			}
			InjectHierarchy(gameObject, reinject, singleton);
		}

		public GameObject Instantiate(GameObject prefab, Transform parent = null) =>
			InstantiateUnity(prefab, parent, false);

		internal GameObject Instantiate(GameObject prefab, Transform parent, bool singleton) =>
			InstantiateUnity(prefab, parent, false, singleton);

		public T Instantiate<T>(T prefab, Transform parent = null) where T : MonoBehaviour =>
			InstantiateComponent(prefab, parent, false);

		internal T InstantiateComponent<T>(T prefab, Transform parent, bool owned, bool singleton = false)
			where T : MonoBehaviour => InstantiateUnity(prefab, parent, owned, singleton);

		internal T CreateComponent<T>(string name, Transform parent) where T : MonoBehaviour
		{
			CheckUnity();
			UnityHierarchy.ValidateParent(parent);
			GameObject root = new GameObject(string.IsNullOrWhiteSpace(name) ? typeof(T).Name : name);
			root.SetActive(false);
			try
			{
				root.transform.SetParent(parent, false);
				T component = root.AddComponent<T>();
				CompleteUnityObject(root, true, true);
				return component;
			}
			catch
			{
				UnityHierarchy.Destroy(root);
				throw;
			}
		}

		private T InstantiateUnity<T>(T prefab, Transform parent, bool owned, bool singleton = false) where T : Object
		{
			CheckUnity();
			if (prefab == null)
			{
				throw new ArgumentNullException(nameof(prefab));
			}
			if (UnityHierarchy.GetRoot(prefab).TryGetComponent(out LifetimeScope _))
			{
				throw Failure("Instantiate a LifetimeScope prefab through LifetimeScope.CreateChildFromPrefab.");
			}
			T instance = UnityHierarchy.CloneInactive(prefab, parent, out bool active);
			GameObject root = UnityHierarchy.GetRoot(instance);
			try
			{
				CompleteUnityObject(root, active, owned, singleton);
				return instance;
			}
			catch
			{
				UnityHierarchy.Destroy(root);
				throw;
			}
		}

		private void CompleteUnityObject(GameObject root, bool active, bool owned, bool singleton = false)
		{
			_tree.Operations++;
			try
			{
				InjectHierarchy(root, false, singleton);
				if (owned)
				{
					_owned.Add(new OwnedGameObject(root));
				}
				root.SetActive(active);
			}
			finally
			{
				_tree.Operations--;
			}
		}

		private void InjectHierarchy(GameObject gameObject, bool reinject, bool singleton)
		{
			List<MonoBehaviour> components = new List<MonoBehaviour>(UnityHierarchy.Components<MonoBehaviour>(gameObject.transform));
			foreach (MonoBehaviour component in components)
			{
				if (component != null)
				{
					Inject(component, reinject, singleton);
				}
			}
		}

		/// <summary>Injects the scope's own hierarchy, skipping LifetimeScopes and nested scope branches.</summary>
		internal void InjectScopeHierarchy(Transform root)
		{
			CheckUnity();
			_tree.Operations++;
			try
			{
				List<MonoBehaviour> components = new List<MonoBehaviour>(UnityHierarchy.Components<MonoBehaviour>(root));
				foreach (MonoBehaviour component in components)
				{
					if (component != null && component is not LifetimeScope)
					{
						Inject(component);
					}
				}
			}
			finally
			{
				_tree.Operations--;
			}
		}

		private sealed class OwnedGameObject : IDisposable
		{
			private readonly GameObject _root;
			internal OwnedGameObject(GameObject root) => _root = root;
			public void Dispose() => UnityHierarchy.Destroy(_root);
		}

		private void CheckUnity()
		{
			EnsureAlive();
			CheckRequestScope();
			UnityThread.EnsureMainThread();
		}
	}
}
