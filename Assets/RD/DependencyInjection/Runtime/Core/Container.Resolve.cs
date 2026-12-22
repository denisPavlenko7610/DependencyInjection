using System;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		public T Resolve<T>(object key = null) => (T)Resolve(typeof(T), key);

		public object Resolve(Type serviceType, object key = null) =>
			ResolveCore(GetKey(serviceType, key), false, false, out _);

		public bool TryResolve<T>(out T value, object key = null)
		{
			bool found = TryResolve(typeof(T), out object result, key);
			value = found ? (T)result : default;
			return found;
		}

		public bool TryResolve(Type serviceType, out object value, object key = null)
		{
			value = ResolveCore(GetKey(serviceType, key), false, true, out bool found);
			return found;
		}

		public bool IsRegistered<T>(object key = null) => IsRegistered(typeof(T), key);

		public bool IsRegistered(Type serviceType, object key = null)
		{
			EnsureAlive();
			ServiceKey service = GetKey(serviceType, key);
			return !serviceType.ContainsGenericParameters
				&& (IsSelf(service) || Find(service).Items != null || CollectionElement(serviceType) != null);
		}

		// A Singleton may keep its resolver, so it receives one that keeps rejecting Scoped dependencies.
		private IObjectResolver ResolverFor(bool singleton) =>
			singleton ? _singletonResolver ??= new FactoryResolver(this, true, null) : this;

		/// <summary>Every scope provides itself as <see cref="IObjectResolver"/>; it is never registered.</summary>
		internal static bool IsSelf(ServiceKey service) => service.Key == null && service.Type == typeof(IObjectResolver);

		private static ServiceKey GetKey(Type type, object key)
		{
			if (type == null)
			{
				throw new ArgumentNullException(nameof(type));
			}
			return new ServiceKey(type, key);
		}

		private object ResolveCore(ServiceKey service, bool singleton, bool optional, out bool found)
		{
			EnsureAlive();
			List<Frame> frames = _tree.Frames;
			if (frames.Count != 0)
			{
				Frame requester = frames[^1];
				if (!IsAncestorOf(requester.Scope))
				{
					throw Failure($"Captive dependency: '{requester.Scope.Name}' cannot resolve from '{Name}'.");
				}
				singleton |= requester.Singleton;
			}

			if (IsSelf(service))
			{
				found = true;
				return ResolverFor(singleton);
			}

			if (!_bindings.TryGetValue(service, out Binding binding))
			{
				binding = Bind(service);
				if (binding == null)
				{
					found = false;
					return optional ? null : throw Failure($"Missing registration: '{service}'.");
				}
				_bindings.Add(service, binding);
			}
			found = true;

			if (binding.Element != null)
			{
				(Container Owner, Registration Registration)[] members = binding.Members;
				Array result = Array.CreateInstance(binding.Element, members.Length);
				object[] references = result as object[];
				for (int index = 0; index < members.Length; index++)
				{
					object member = Get(members[index], singleton);
					if (references != null)
					{
						references[index] = member;
					}
					else
					{
						result.SetValue(member, index);
					}
				}
				return result;
			}

			Registration registration = binding.Registration;
			object instance = binding.Instance;
			if (instance != null && !(singleton && registration.Lifetime == Lifetime.Scoped))
			{
				if (instance is Object)
				{
					EnsureResultAlive(instance, registration);
				}
				return instance;
			}
			instance = Get((binding.Owner, registration), singleton);
			if (registration.Lifetime != Lifetime.Transient)
			{
				binding.Instance = instance;
			}
			return instance;
		}

		/// <summary>Resolves the lookup part of a request once; registrations never change after a scope is built.</summary>
		private Binding Bind(ServiceKey service)
		{
			(Container owner, List<Registration> registrations) = Find(service);
			if (registrations != null && !service.Type.ContainsGenericParameters)
			{
				if (IsAmbiguous(service, owner, registrations))
				{
					throw Failure($"Ambiguous registration for '{service}'. Resolve a collection.");
				}
				return new Binding { Owner = owner, Registration = registrations[0].Close(service.Type) };
			}
			Type element = CollectionElement(service.Type);
			if (element == null)
			{
				return null;
			}
			List<(Container Owner, Registration Registration)> members = new List<(Container Owner, Registration Registration)>();
			foreach ((Container Owner, Registration Registration) member in Collect(new ServiceKey(element, service.Key)))
			{
				members.Add(member);
			}
			return new Binding { Element = element, Members = members.ToArray() };
		}

		private object Get((Container Owner, Registration Registration) binding, bool singleton)
		{
			Registration registration = binding.Registration;
			Container owner = OwnerOf(binding);
			Frame frame = new Frame(owner, registration, singleton || registration.Lifetime == Lifetime.Singleton);
			CheckLifetime(frame, singleton);
			if (registration.Lifetime != Lifetime.Transient
				&& owner._instances.TryGetValue(registration, out object value))
			{
				if (value is Object)
				{
					EnsureResultAlive(value, registration);
				}
				return value;
			}

			List<Frame> frames = _tree.Frames;
			CheckCycle(frames, frame);
			if (registration.Services.Length == 0)
			{
				Validate(binding, singleton, new List<Frame>(), new HashSet<Frame>());
			}

			frames.Add(frame);
			try
			{
				value = registration.Borrowed;
				if (value == null || registration.Unity && registration.Factory != null)
				{
					bool constructed = registration.Factory == null;
					if (!constructed)
					{
						value = registration.Factory(owner, registration.GeneratedDependencies != null ? owner : new FactoryResolver(owner, frame.Singleton, registration));
					}
					else
					{
						value = owner.Construct(registration.Constructor, frame.Singleton);
					}

					if (!registration.Unity && value is IDisposable disposable && value is not Object)
					{
						owner.Claim(disposable, registration);
					}
					// A constructor cannot return null, another type or a Unity object; factories can.
					if (!constructed)
					{
						EnsureResultAlive(value, registration);
					}
					if (!registration.Unity && value is Object)
					{
						throw Failure(
							"Invalid factory result: Unity objects require Unity component registration or RegisterInstance."
						);
					}
				}
				else
				{
					EnsureResultAlive(value, registration);
				}

				if (registration.Lifetime != Lifetime.Transient)
				{
					owner._instances.Add(registration, value);
				}
				return value;
			}
			catch (Exception exception)
			{
				AttachPath(exception);
				throw;
			}
			finally
			{
				frames.RemoveAt(frames.Count - 1);
			}
		}

		private object Construct(ConstructorPlan plan, bool singleton)
		{
			object[] arguments = plan.RentArguments();
			try
			{
				for (int index = 0; index < arguments.Length; index++)
				{
					arguments[index] = plan.Values?[index] ?? ResolveCore(plan.Parameters[index], singleton, false, out _);
				}
				return InjectionPlan.Invoke(plan.Constructor, null, arguments);
			}
			finally
			{
				plan.ReturnArguments(arguments);
			}
		}

		private object[] Arguments(ServiceKey[] parameters, bool singleton)
		{
			if (parameters.Length == 0)
			{
				return Array.Empty<object>();
			}
			object[] arguments = new object[parameters.Length];
			for (int index = 0; index < parameters.Length; index++)
			{
				arguments[index] = ResolveCore(parameters[index], singleton, false, out _);
			}
			return arguments;
		}

		private Container OwnerOf((Container Owner, Registration Registration) binding) =>
			binding.Registration.Lifetime == Lifetime.Singleton || binding.Registration.Unity && binding.Registration.Borrowed != null
				? binding.Owner : this;

		private static bool IsAmbiguous(ServiceKey key, Container owner, List<Registration> registrations) =>
			registrations.Count != 1 || registrations[0].Collection && !registrations[0].Override &&
			owner._parent != null && owner._parent.Find(key).Items != null;

		private (Container Owner, List<Registration> Items) Find(ServiceKey key)
		{
			for (Container level = this; level != null; level = level._parent)
			{
				if (level.FindLocal(key) is { } matches)
				{
					return (level, matches);
				}
			}
			return (null, null);
		}

		private List<Registration> FindLocal(ServiceKey key)
		{
			if (_services.TryGetValue(key, out List<Registration> matches))
			{
				return matches;
			}
			return key.Type.IsConstructedGenericType
				&& _services.TryGetValue(new ServiceKey(key.Type.GetGenericTypeDefinition(), key.Key), out matches)
					? matches
					: null;
		}

		private IEnumerable<(Container Owner, Registration Registration)> Collect(ServiceKey key)
		{
			Stack<(Container Scope, List<Registration> Matches)> levels = new Stack<(Container Scope, List<Registration> Matches)>();
			for (Container level = this; level != null; level = level._parent)
			{
				if (level.FindLocal(key) is not { } matches)
				{
					continue;
				}
				levels.Push((level, matches));
				if (matches.Exists(registration => registration.Override))
				{
					break;
				}
			}
			while (levels.Count != 0)
			{
				(Container scope, List<Registration> matches) = levels.Pop();
				foreach (Registration registration in matches)
				{
					yield return (scope, registration.Close(key.Type));
				}
			}
		}

		private static Type CollectionElement(Type type)
		{
			if (type.IsSZArray)
			{
				return type.GetElementType();
			}
			if (type.IsConstructedGenericType)
			{
				Type definition = type.GetGenericTypeDefinition();
				if (definition == typeof(IReadOnlyList<>) || definition == typeof(IEnumerable<>))
				{
					return type.GetGenericArguments()[0];
				}
			}
			return null;
		}

		private void EnsureResultAlive(object value, Registration registration)
		{
			if (value is Object unityObject)
			{
				UnityThread.EnsureMainThread();
				if (unityObject == null)
				{
					throw Failure($"Destroyed Unity object for '{registration.Implementation}'.");
				}
			}
			if (value == null || !registration.Implementation.IsInstanceOfType(value))
			{
				throw Failure($"Invalid factory result for '{registration.Implementation}'.");
			}
		}
	}
}
