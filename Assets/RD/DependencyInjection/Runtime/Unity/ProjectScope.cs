using UnityEngine;

namespace RD.DependencyInjection
{
	/// <summary>
	/// The optional application-wide scope from <see cref="DependencyInjectionSettings"/>. It is created on first use,
	/// survives scene loads and parents every LifetimeScope that has no parent of its own.
	/// </summary>
	internal static class ProjectScope
	{
		private static LifetimeScope _prefab;
		private static LifetimeScope _instance;
		private static bool _loaded;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void Reset()
		{
			_prefab = null;
			_instance = null;
			_loaded = false;
		}

		/// <summary>The parent the project scope offers to <paramref name="scope"/>, or null.</summary>
		internal static LifetimeScope For(LifetimeScope scope)
		{
			if (!Application.isPlaying)
			{
				return null;
			}
			if (!_loaded)
			{
				DependencyInjectionSettings settings =
					Resources.Load<DependencyInjectionSettings>(DependencyInjectionSettings.ResourceName);
				_prefab = settings != null ? settings.ProjectScope : null;
				_loaded = true;
			}
			if (_instance == null)
			{
				if (_prefab == null || scope == _prefab)
				{
					return null;
				}
				LifetimeScope clone = UnityHierarchy.CloneInactive(_prefab, null, out bool active);
				Object.DontDestroyOnLoad(clone.gameObject);
				// Assigned before activation, so the clone's own Awake does not ask for a project parent.
				_instance = clone;
				clone.gameObject.SetActive(active);
			}
			return scope == _instance ? null : _instance;
		}
	}
}
