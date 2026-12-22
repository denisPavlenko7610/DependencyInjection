using System;
using System.Collections.Generic;

namespace RD.DependencyInjection
{
	public sealed class RegistrationBuilder
	{
		private readonly ContainerBuilder _builder;
		private readonly Type _implementation;
		private readonly Lifetime _lifetime;
		private readonly bool _unity;
		private readonly List<Type> _services = new();
		private Func<Container, IObjectResolver, object> _factory;
		private object _instance;
		private object _key;
		private ServiceKey[] _generatedDependencies;
		private List<SuppliedParameter> _parameters;
		private bool _explicitServices;
		private bool _override;
		private bool _collection;
		private bool _eager;
		private bool _entryPoint;

		internal RegistrationBuilder(ContainerBuilder builder, Type service, Type implementation, Lifetime lifetime,
			Func<Container, IObjectResolver, object> factory, object instance, bool unity)
		{
			_builder = builder;
			_implementation = implementation;
			_lifetime = lifetime;
			_factory = factory;
			_instance = instance;
			_unity = unity;
			ValidateService(service);
			_services.Add(service);
		}

		public RegistrationBuilder As<T>() => As(typeof(T));

		public RegistrationBuilder As(Type service)
		{
			_builder.EnsureMutable();
			ValidateService(service);
			if (!_explicitServices)
			{
				_services.Clear();
				_explicitServices = true;
			}
			if (!_services.Contains(service))
			{
				_services.Add(service);
			}
			return this;
		}

		public RegistrationBuilder AsSelf() => As(_implementation);

		public RegistrationBuilder AsImplementedInterfaces()
		{
			_builder.EnsureMutable();
			Type[] interfaces = _implementation.GetInterfaces();
			Array.Sort(interfaces, (first, second) =>
				string.CompareOrdinal(first.AssemblyQualifiedName, second.AssemblyQualifiedName));
			foreach (Type contract in interfaces)
			{
				if (contract == typeof(IDisposable) || contract == typeof(IAsyncDisposable) ||
				    contract == typeof(IInitializable) || contract == typeof(IStartable) || contract == typeof(ITickable) ||
					contract == typeof(IFixedTickable) || contract == typeof(ILateTickable) ||
					contract == typeof(IAsyncStartable) || contract == typeof(IObjectResolver))
				{
					continue;
				}

				Type service = _implementation.IsGenericTypeDefinition && contract.ContainsGenericParameters
					? contract.GetGenericTypeDefinition() : contract;
				if (Registration.IsAssignable(service, _implementation))
				{
					As(service);
				}
			}
			if (!_explicitServices)
			{
				throw new InvalidOperationException($"'{_implementation}' implements no eligible service interfaces.");
			}
			return this;
		}

		/// <summary>Passes a value to the constructor parameter declared as <typeparamref name="T"/>.</summary>
		public RegistrationBuilder WithParameter<T>(T value) => AddParameter(null, typeof(T), value);

		/// <summary>Passes a value to the constructor parameter with this name.</summary>
		public RegistrationBuilder WithParameter(string name, object value) =>
			AddParameter(name ?? throw new ArgumentNullException(nameof(name)), null, value);

		private RegistrationBuilder AddParameter(string name, Type type, object value)
		{
			_builder.EnsureMutable();
			if (value == null)
			{
				throw new ArgumentNullException(nameof(value));
			}
			if (_factory != null || _instance != null)
			{
				throw new InvalidOperationException("WithParameter applies to constructor registrations only.");
			}
			(_parameters ??= new()).Add(new SuppliedParameter(name, type, value));
			return this;
		}

		public RegistrationBuilder Keyed(object key)
		{
			_builder.EnsureMutable();
			_key = key ?? throw new ArgumentNullException(nameof(key));
			return this;
		}

		public RegistrationBuilder Override()
		{
			_builder.EnsureMutable();
			_override = true;
			return this;
		}

		public RegistrationBuilder IntoCollection()
		{
			_builder.EnsureMutable();
			_collection = true;
			return this;
		}

		public RegistrationBuilder NonLazy()
		{
			_builder.EnsureMutable();
			if (_lifetime == Lifetime.Transient || _implementation.IsGenericTypeDefinition)
			{
				throw new InvalidOperationException("NonLazy requires a closed Singleton or Scoped registration.");
			}

			_eager = true;
			return this;
		}

		internal RegistrationBuilder EntryPoint()
		{
			NonLazy();
			_entryPoint = true;
			return this;
		}

		internal RegistrationBuilder WithGeneratedDependencies(ServiceKey[] dependencies)
		{
			_generatedDependencies = dependencies;
			return this;
		}

		internal Registration Freeze() => new(_implementation, _lifetime, _services.ToArray(), _key,
			_override, _collection, _eager, _entryPoint, _unity, _factory, _instance, _generatedDependencies,
			_parameters?.ToArray());

		internal void Release()
		{
			_factory = null;
			_instance = null;
			_key = null;
			_parameters = null;
		}

		private void ValidateService(Type service)
		{
			if (service == null || service == typeof(void) || service.IsByRef || service.IsByRefLike || service.IsPointer ||
			    service.ContainsGenericParameters && !service.IsGenericTypeDefinition ||
			    !Registration.IsAssignable(service, _implementation))
			{
				throw new ArgumentException($"'{_implementation}' cannot be exposed as '{service}'.", nameof(service));
			}
			if (service == typeof(IObjectResolver))
			{
				throw new ArgumentException("IObjectResolver is provided by every scope and cannot be registered.",
					nameof(service));
			}
		}
	}
}
