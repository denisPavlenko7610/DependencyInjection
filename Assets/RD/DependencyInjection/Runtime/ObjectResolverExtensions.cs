using System;
using UnityEngine;

namespace RD.DependencyInjection
{
	/// <summary>
	/// Scope operations for code that receives an <see cref="IObjectResolver"/>, such as spawners and factories.
	/// </summary>
	public static class ObjectResolverExtensions
	{
		/// <summary>Invokes the target's <c>[Inject]</c> methods with dependencies from this scope.</summary>
		public static void Inject(this IObjectResolver resolver, object instance) =>
			ScopeOf(resolver).Inject(instance, false, IsSingleton(resolver));

		/// <summary>Injects every MonoBehaviour in the hierarchy, stopping at nested LifetimeScopes.</summary>
		public static void InjectGameObject(this IObjectResolver resolver, GameObject gameObject) =>
			ScopeOf(resolver).InjectGameObject(gameObject, false, IsSingleton(resolver));

		/// <summary>Clones a prefab, injects it before activation and returns it to the caller.</summary>
		public static GameObject Instantiate(this IObjectResolver resolver, GameObject prefab, Transform parent = null) =>
			ScopeOf(resolver).Instantiate(prefab, parent, IsSingleton(resolver));

		/// <summary>Clones a component prefab, injects it before activation and returns it to the caller.</summary>
		public static T Instantiate<T>(this IObjectResolver resolver, T prefab, Transform parent = null)
			where T : MonoBehaviour => ScopeOf(resolver).InstantiateComponent(prefab, parent, false, IsSingleton(resolver));

		/// <summary>Creates a child scope of this scope. The caller owns and disposes it.</summary>
		public static Container CreateScope(this IObjectResolver resolver, Action<ContainerBuilder> configure = null,
			string name = null) => ScopeOf(resolver).CreateScope(configure, name);

		private static bool IsSingleton(IObjectResolver resolver) => resolver is Container.FactoryResolver { Singleton: true };

		private static Container ScopeOf(IObjectResolver resolver) => resolver switch
		{
			Container scope => scope,
			Container.FactoryResolver factory => factory.Scope,
			null => throw new ArgumentNullException(nameof(resolver)),
			_ => throw new ArgumentException($"'{resolver.GetType()}' is not a RD.DependencyInjection scope.",
				nameof(resolver)),
		};
	}
}
