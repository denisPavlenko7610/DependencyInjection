using UnityEngine;

namespace RD.DependencyInjection
{
	/// <summary>Project-wide settings, loaded from a Resources folder. Create it with Window > RD > DI Project Settings.</summary>
	internal sealed class DependencyInjectionSettings : ScriptableObject
	{
		internal const string ResourceName = "DependencyInjectionSettings";

		[SerializeField, Tooltip("LifetimeScope prefab that parents every scope without a parent. It survives scene loads.")]
		private LifetimeScope _projectScope;

		internal LifetimeScope ProjectScope => _projectScope;
	}
}
