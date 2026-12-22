using System;
using System.Collections.Generic;

namespace RD.DependencyInjection
{
	[Obsolete("Hand-written generated injection is deprecated and will be removed in 2.0. Use RegisterFactory or [Inject] methods.")]
	[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
	public sealed class GenerateDependencyInjectionAttribute : Attribute
	{
		public GenerateDependencyInjectionAttribute(Type type) => Type = type;
		public Type Type { get; }
	}

	public sealed partial class ContainerBuilder
	{
		private Dictionary<Type, Func<IObjectResolver, object, Action>> _generatedInjection = new Dictionary<Type, Func<IObjectResolver, object, Action>>();

		[Obsolete("Hand-written generated injection is deprecated and will be removed in 2.0. Use RegisterFactory or [Inject] methods.")]
		public RegistrationBuilder RegisterGenerated<T>(Func<IObjectResolver, T> create, Lifetime lifetime,
			params Type[] dependencies) where T : class
		{
			EnsureMutable();
			if (create == null)
			{
				throw new ArgumentNullException(nameof(create));
			}
			if (dependencies == null)
			{
				throw new ArgumentNullException(nameof(dependencies));
			}
			ServiceKey[] parameters = new ServiceKey[dependencies.Length];
			for (int index = 0; index < parameters.Length; index++)
			{
				Type type = dependencies[index];
				if (type == null || type.IsByRefLike || type.IsPointer || type.IsByRef || type.ContainsGenericParameters)
				{
					throw new ArgumentException($"Invalid generated dependency '{type}'.", nameof(dependencies));
				}
				parameters[index] = new ServiceKey(type, null);
			}
			return RegisterFactory(create, lifetime).WithGeneratedDependencies(parameters);
		}

		[Obsolete("Hand-written generated injection is deprecated and will be removed in 2.0. Use RegisterFactory or [Inject] methods.")]
		public void UseGeneratedInjection<T>(Func<IObjectResolver, T, Action> bind) where T : class
		{
			EnsureMutable();
			if (bind == null)
			{
				throw new ArgumentNullException(nameof(bind));
			}
			if (!_generatedInjection.TryAdd(typeof(T), (resolver, target) => bind(resolver, (T)target)))
			{
				throw new InvalidOperationException($"Generated injection for '{typeof(T)}' was already supplied.");
			}
		}
	}

	public sealed partial class Container
	{
		private Dictionary<Type, Func<IObjectResolver, object, Action>> _generatedInjection;

		private Func<IObjectResolver, object, Action> FindGeneratedInjection(Type type)
		{
			for (Container level = this; level != null; level = level._parent)
			{
				if (level._generatedInjection.TryGetValue(type, out Func<IObjectResolver, object, Action> bind))
				{
					return bind;
				}
			}
			return null;
		}
	}
}
