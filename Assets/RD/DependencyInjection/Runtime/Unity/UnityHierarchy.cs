using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RD.DependencyInjection
{
	internal static class UnityHierarchy
	{
		private const string StagingObjectName = "DI Prefab Staging";

		internal static IEnumerable<T> Components<T>(Transform root) where T : MonoBehaviour
		{
			Stack<Transform> pending = new Stack<Transform>();
			pending.Push(root);
			while (pending.Count != 0)
			{
				Transform transform = pending.Pop();
				if (transform != root && transform.TryGetComponent(out LifetimeScope _))
				{
					continue;
				}
				foreach (T component in transform.GetComponents<T>())
				{
					if (component != null)
					{
						yield return component;
					}
				}
				for (int index = transform.childCount - 1; index >= 0; index--)
				{
					pending.Push(transform.GetChild(index));
				}
			}
		}

		internal static T CloneInactive<T>(T prefab, Transform parent, out bool active)
			where T : Object
		{
			ValidateParent(parent);
			GameObject stage = new GameObject(StagingObjectName) { hideFlags = HideFlags.HideAndDontSave };
			stage.SetActive(false);
			try
			{
				T instance = Object.Instantiate(prefab, stage.transform, false);
				GameObject root = GetRoot(instance);
				active = root.activeSelf;
				root.SetActive(false);
				root.transform.SetParent(parent, false);
				return instance;
			}
			finally
			{
				Destroy(stage);
			}
		}

		internal static GameObject GetRoot(Object instance) =>
			instance is Component component ? component.gameObject : (GameObject)instance;

		internal static void ValidateParent(Transform parent)
		{
			if (!ReferenceEquals(parent, null) && parent == null)
			{
				throw new ArgumentException("Parent transform has been destroyed.", nameof(parent));
			}
		}

		internal static void Destroy(GameObject gameObject)
		{
			if (gameObject == null)
			{
				return;
			}
			if (Application.isPlaying)
			{
				Object.Destroy(gameObject);
			}
			else
			{
				Object.DestroyImmediate(gameObject);
			}
		}
	}
}
