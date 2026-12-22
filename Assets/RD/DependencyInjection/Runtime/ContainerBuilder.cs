using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace RD.DependencyInjection
{
	public sealed partial class ContainerBuilder
	{
		private readonly OwnerThreadGuard _thread = new();
		private readonly List<RegistrationBuilder> _definitions = new();
		private bool _built;
		private readonly List<Action<IObjectResolver>> _buildCallbacks = new();

		/// <summary>Runs after eager construction and before <see cref="IInitializable.Initialize"/>.</summary>
		internal Action<Container> Composed { get; set; }

		public RegistrationBuilder Register<T>(Lifetime lifetime) where T : class =>
			Register(typeof(T), typeof(T), lifetime);

		public RegistrationBuilder Register<TService, TImplementation>(Lifetime lifetime)
			where TService : class where TImplementation : class, TService => Register(
			typeof(TService),
			typeof(TImplementation),
			lifetime
		);

		public RegistrationBuilder Register(Type implementationType, Lifetime lifetime) =>
			Register(implementationType, implementationType, lifetime);

		public RegistrationBuilder Register(Type serviceType, Type implementationType, Lifetime lifetime)
		{
			EnsureMutable();
			if (implementationType == null
				|| !implementationType.IsClass
				|| implementationType.IsAbstract
				|| implementationType.IsArray
				|| typeof(Delegate).IsAssignableFrom(implementationType)
				|| typeof(Object).IsAssignableFrom(implementationType))
			{
				throw new ArgumentException(
					$"Invalid implementation type '{implementationType}'.",
					nameof(implementationType)
				);
			}

			return Add(serviceType, implementationType, lifetime);
		}

		public RegistrationBuilder RegisterInstance<T>(T instance) where T : class =>
			RegisterInstance(typeof(T), instance);

		public RegistrationBuilder RegisterInstance(Type serviceType, object instance)
		{
			EnsureMutable();
			if (instance is Object unityObject)
			{
				UnityThread.EnsureMainThread();
				if (unityObject == null)
				{
					throw new ArgumentNullException(nameof(instance));
				}
			}
			if (instance == null)
			{
				throw new ArgumentNullException(nameof(instance));
			}

			return Add(serviceType, instance.GetType(), Lifetime.Singleton, instance: instance);
		}

		public RegistrationBuilder RegisterFactory<T>(Func<IObjectResolver, T> factory, Lifetime lifetime)
			where T : class
		{
			EnsureMutable();
			if (factory == null)
			{
				throw new ArgumentNullException(nameof(factory));
			}

			return RegisterFactory(typeof(T), resolver => factory(resolver), lifetime);
		}

		public RegistrationBuilder RegisterFactory(
			Type serviceType,
			Func<IObjectResolver, object> factory,
			Lifetime lifetime
		)
		{
			EnsureMutable();
			if (factory == null)
			{
				throw new ArgumentNullException(nameof(factory));
			}
			if (serviceType == null
				|| serviceType.ContainsGenericParameters
				|| typeof(Object).IsAssignableFrom(serviceType))
			{
				throw new ArgumentException(
					$"Invalid managed factory service type '{serviceType}'.",
					nameof(serviceType)
				);
			}

			return Add(serviceType, serviceType, lifetime, factory: (scope, resolver) => factory(resolver));
		}

		public RegistrationBuilder RegisterFactory<TArgument, TResult>(
			Func<IObjectResolver, Func<TArgument, TResult>> factory,
			Lifetime lifetime
		) where TResult : class
		{
			EnsureMutable();
			if (factory == null)
			{
				throw new ArgumentNullException(nameof(factory));
			}

			return Add(
				typeof(Func<TArgument, TResult>),
				typeof(Func<TArgument, TResult>),
				lifetime,
				factory: (scope, resolver) =>
				{
					Func<TArgument, TResult> create = factory(resolver)
						?? throw new InvalidOperationException("Invalid factory result: delegate is null.");
					return (Func<TArgument, TResult>)(argument => scope.InvokeFactory(resolver, create, argument));
				}
			);
		}

		/// <summary>
		/// Runs once the scope is composed: after NonLazy services and hierarchy injection, before
		/// <see cref="IInitializable.Initialize"/>. An exception fails Build.
		/// </summary>
		public void RegisterBuildCallback(Action<IObjectResolver> callback)
		{
			EnsureMutable();
			_buildCallbacks.Add(callback ?? throw new ArgumentNullException(nameof(callback)));
		}

		public Container Build(string name = null) => Build(null, name);

		internal Container Build(Container parent, string name)
		{
			EnsureMutable();
			_built = true;
			Dictionary<Type, Func<IObjectResolver, object, Action>> generated = _generatedInjection;
			_generatedInjection = null;
			List<Registration> registrations = new List<Registration>(_definitions.Count);
			try
			{
				foreach (RegistrationBuilder definition in _definitions)
				{
					registrations.Add(definition.Freeze());
				}
			}
			finally
			{
				foreach (RegistrationBuilder definition in _definitions)
				{
					definition.Release();
				}
				_definitions.Clear();
				HierarchyRoot = null;
			}

			Action<Container> composed = Composed;
			Composed = null;
			if (_buildCallbacks.Count != 0)
			{
				Action<Container> injectHierarchy = composed;
				Action<IObjectResolver>[] callbacks = _buildCallbacks.ToArray();
				_buildCallbacks.Clear();
				composed = scope =>
				{
					injectHierarchy?.Invoke(scope);
					foreach (Action<IObjectResolver> callback in callbacks)
					{
						callback(scope);
					}
				};
			}
			return Container.Build(parent, name, registrations, generated, composed);
		}

		internal void EnsureMutable()
		{
			_thread.EnsureOwnerThread();
			if (_built)
			{
				throw new InvalidOperationException("The builder is immutable after Build.");
			}
		}

		private RegistrationBuilder Add(
			Type service,
			Type implementation,
			Lifetime lifetime,
			Func<Container, IObjectResolver, object> factory = null,
			object instance = null,
			bool unity = false
		)
		{
			EnsureMutable();
			if (lifetime is < Lifetime.Singleton or > Lifetime.Transient)
			{
				throw new ArgumentOutOfRangeException(nameof(lifetime));
			}

			RegistrationBuilder definition = new RegistrationBuilder(this, service, implementation, lifetime, factory, instance, unity);
			_definitions.Add(definition);
			return definition;
		}
	}
}
