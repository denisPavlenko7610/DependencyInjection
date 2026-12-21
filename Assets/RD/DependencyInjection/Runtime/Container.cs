using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using RD.DependencyInjection.Internal;
using Object = UnityEngine.Object;

namespace RD.DependencyInjection
{
	public sealed partial class Container : IObjectResolver, IDisposable
	{
		public const string DependencyPathDataKey = "RD.DependencyInjection.DependencyPath";
		private const int MaximumGraphDepth = 256;
		private readonly OwnerThreadGuard _thread = new();
		private readonly Dictionary<ServiceKey, List<Registration>> _services = new();
		private readonly Dictionary<Registration, object> _instances = new();
		private readonly Dictionary<ServiceKey, Binding> _bindings = new();
		private readonly List<Container> _children = new();
		private readonly CompositeDisposable _owned = new();
		private Container _parent;
		private Tree _tree;
		private bool _disposed;

		public string Name { get; }
		public bool IsDisposed
		{
			get
			{
				_thread.EnsureOwnerThread();
				return _disposed;
			}
		}

		partial void RegisterDiagnostics();
		partial void AttachDiagnosticsOwner(Object owner);

		internal void SetDiagnosticsOwner(Object owner) => AttachDiagnosticsOwner(owner);

		private Container(Container parent, string name)
		{
			_parent = parent;
			_tree = parent?._tree ?? new Tree();
			Name = string.IsNullOrWhiteSpace(name) ? (parent == null ? "Root" : "Scope") : name;
		}

		internal static Container Build(Container parent, string name, List<Registration> registrations,
			Dictionary<Type, Func<IObjectResolver, object, Action>> generated)
		{
			Container scope = new Container(parent, name) { _generatedInjection = generated };
			parent?._children.Add(scope);
			try
			{
				scope._tree.Operations++;
				try
				{
					scope.Configure(registrations);
				}
				finally
				{
					scope._tree.Operations--;
				}
				scope.RegisterDiagnostics();
				return scope;
			}
			catch (Exception failure)
			{
				try
				{
					scope.DisposeBranch();
				}
				catch (Exception cleanup)
				{
					throw new AggregateException("Scope build and cleanup failed.", failure, cleanup);
				}
				throw;
			}
		}

		private void Configure(List<Registration> registrations)
		{
			foreach (Registration registration in registrations)
			{
				foreach (Type service in registration.Services)
				{
					ServiceKey key = new ServiceKey(service, registration.Key);
					if (!_services.TryGetValue(key, out List<Registration> local))
					{
						if (!registration.Override
							&& !registration.Collection
							&& _parent != null
							&& _parent.HasRegistrationToOverride(key))
						{
							throw Failure($"Service '{key}' is inherited. Use Override() or IntoCollection().");
						}
						_services.Add(key, local = new List<Registration>());
					}
					if (local.Count != 0 && (!registration.Collection || !local[0].Collection))
					{
						throw Failure(
							$"Service '{key}' is registered more than once. Use IntoCollection() on all local contributions."
						);
					}
					local.Add(registration);
				}

				if (registration.Borrowed != null)
				{
					MarkBorrowed(registration.Borrowed);
				}
			}

			if (registrations.Count == 0)
			{
				return;
			}

			List<(Container Scope, Registration Registration, bool Singleton)> path = new List<(Container Scope, Registration Registration, bool Singleton)>();
			HashSet<(Container Scope, Registration Registration, bool Singleton)> validated = new HashSet<(Container Scope, Registration Registration, bool Singleton)>();
			HashSet<ServiceKey> keys = new HashSet<ServiceKey>();
			for (Container level = this; level != null; level = level._parent)
			{
				foreach (ServiceKey key in level._services.Keys)
				{
					if (!keys.Add(key) || key.Type.IsGenericTypeDefinition)
					{
						continue;
					}
					foreach ((Container Owner, Registration Registration) binding in Collect(key))
					{
						Validate(binding, false, path, validated);
					}
				}
			}

			foreach (Registration registration in registrations)
			{
				if (!registration.Eager)
				{
					continue;
				}
				object instance = Get((this, registration), false);
				if (registration.EntryPoint)
				{
					AddEntryPoint(instance);
				}
			}
			InitializeEntryPoints();
		}

		public Container CreateScope(Action<ContainerBuilder> configure = null, string name = null)
		{
			EnsureAlive();
			if (_tree.IsBusy)
			{
				throw Failure("Cannot create a scope during active graph construction.");
			}

			_tree.Operations++;
			try
			{
				ContainerBuilder builder = new ContainerBuilder();
				configure?.Invoke(builder);
				return builder.Build(this, name);
			}
			finally
			{
				_tree.Operations--;
			}
		}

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
			return !serviceType.ContainsGenericParameters && (Find(service).Items != null || CollectionElement(serviceType) != null);
		}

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
			List<(Container Scope, Registration Registration, bool Singleton)> frames = _tree.Frames;
			if (frames.Count != 0)
			{
				(Container Scope, Registration Registration, bool Singleton) requester = frames[^1];
				if (!IsAncestorOf(requester.Scope))
				{
					throw Failure($"Captive dependency: '{requester.Scope.Name}' cannot resolve from '{Name}'.");
				}
				singleton |= requester.Singleton;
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
				for (int index = 0; index < members.Length; index++)
				{
					result.SetValue(Get(members[index], singleton), index);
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
			(Container Scope, Registration Registration, bool Singleton) frame = (Scope: owner, Registration: registration, Singleton: singleton || registration.Lifetime == Lifetime.Singleton);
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

			List<(Container Scope, Registration Registration, bool Singleton)> frames = _tree.Frames;
			CheckCycle(frames, frame);
			if (registration.Services.Length == 0)
			{
				Validate(binding, singleton, new List<(Container Scope, Registration Registration, bool Singleton)>(), new HashSet<(Container Scope, Registration Registration, bool Singleton)>());
			}

			frames.Add(frame);
			try
			{
				value = registration.Borrowed;
				if (value == null || registration.Unity && registration.Factory != null)
				{
					if (registration.Factory != null)
					{
						value = registration.Factory(owner, registration.GeneratedDependencies != null ? owner : new FactoryResolver(owner, frame.Singleton, registration));
					}
					else
					{
						ConstructorPlan plan = registration.Constructor;
						value = InjectionPlan.Invoke(
							plan.Constructor,
							null,
							owner.Arguments(plan.Parameters, frame.Singleton)
						);
					}

					if (!registration.Unity && value is IDisposable disposable && value is not Object)
					{
						owner.Claim(disposable, registration);
					}
					EnsureResultAlive(value, registration);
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

		private void Validate((Container Owner, Registration Registration) binding, bool singleton, List<(Container Scope, Registration Registration, bool Singleton)> path, HashSet<(Container Scope, Registration Registration, bool Singleton)> validated)
		{
			Registration registration = binding.Registration;
			Container scope = OwnerOf(binding);
			(Container Scope, Registration Registration, bool Singleton) frame = (Scope: scope, Registration: registration, Singleton: singleton || registration.Lifetime == Lifetime.Singleton);
			try
			{
				CheckLifetime(frame, singleton);
				CheckCycle(path, frame);
				if (!validated.Add(frame) || registration.Dependencies == null)
				{
					return;
				}
			}
			catch (Exception exception)
			{
				AttachPath(exception, path);
				throw;
			}

			path.Add(frame);
			try
			{
				foreach (ServiceKey parameter in registration.Dependencies)
				{
					(Container owner, List<Registration> matches) = scope.Find(parameter);
					if (matches != null)
					{
						if (IsAmbiguous(parameter, owner, matches))
						{
							throw new InvalidOperationException(
								$"Ambiguous registration for '{parameter}'. Resolve a collection."
							);
						}
						scope.Validate(
							(owner, matches[0].Close(parameter.Type)),
							frame.Singleton,
							path,
							validated
						);
						continue;
					}
					Type element = CollectionElement(parameter.Type);
					if (element == null)
					{
						throw new InvalidOperationException($"Missing registration: '{parameter}'.");
					}
					foreach ((Container Owner, Registration Registration) member in scope.Collect(new ServiceKey(element, parameter.Key)))
					{
						scope.Validate(member, frame.Singleton, path, validated);
					}
				}
			}
			catch (Exception exception)
			{
				AttachPath(exception, path);
				throw;
			}
			finally
			{
				path.RemoveAt(path.Count - 1);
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

		private bool HasRegistrationToOverride(ServiceKey key)
		{
			if (Find(key).Items != null)
			{
				return true;
			}
			if (key.Type.IsGenericTypeDefinition)
			{
				for (Container level = this; level != null; level = level._parent)
				{
					foreach (ServiceKey candidate in level._services.Keys)
					{
						if (candidate.Type.IsConstructedGenericType &&
						    candidate.Type.GetGenericTypeDefinition() == key.Type && Equals(candidate.Key, key.Key))
						{
							return true;
						}
					}
				}
			}
			return false;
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

		private static void CheckLifetime((Container Scope, Registration Registration, bool Singleton) frame, bool singleton)
		{
			if (singleton && frame.Registration.Lifetime == Lifetime.Scoped)
			{
				throw new InvalidOperationException(
					$"Captive dependency: a Singleton cannot capture Scoped '{frame.Registration.Implementation}'."
				);
			}
		}

		private static void CheckCycle(List<(Container Scope, Registration Registration, bool Singleton)> path, (Container Scope, Registration Registration, bool Singleton) frame)
		{
			foreach ((Container Scope, Registration Registration, bool Singleton) candidate in path)
			{
				if (candidate.Scope == frame.Scope && candidate.Registration == frame.Registration)
				{
					throw new InvalidOperationException($"Circular dependency at '{frame.Registration.Implementation}'.");
				}
			}
			if (path.Count >= MaximumGraphDepth)
			{
				throw new InvalidOperationException($"Dependency graph exceeded {MaximumGraphDepth} levels.");
			}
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

		private void MarkBorrowed(object instance)
		{
			if (instance is not IDisposable)
			{
				return;
			}
			Ownership claim = _tree.Ownership.GetOrCreateValue(instance);
			if (claim.Token != null)
			{
				throw Failure("Ownership conflict: a container-owned object cannot be registered as borrowed.");
			}
			claim.Borrowed = true;
		}

		private void Claim(IDisposable instance, Registration registration)
		{
			Ownership claim = _tree.Ownership.GetOrCreateValue(instance);
			object token = _ownershipToken;
			if (claim.Borrowed
				|| claim.Token != null
				&& (!ReferenceEquals(claim.Token, token)
					|| !claim.Registration.TryGetTarget(out Registration previous)
					|| previous != registration))
			{
				throw Failure("Ownership conflict: factory returned a borrowed or already owned object.");
			}
			if (claim.Token == null)
			{
				claim.Token = token;
				claim.Registration = new WeakReference<Registration>(registration);
				_owned.Add(instance);
			}
		}

		private readonly object _ownershipToken = new();

		public void Dispose()
		{
			_thread.EnsureOwnerThread();
			if (_disposed)
			{
				return;
			}
			if (_tree.IsBusy || _tree.Disposals != 0)
			{
				throw Failure("Cannot dispose a scope during active graph construction.");
			}
			DisposeBranch();
		}

		private void DisposeBranch()
		{
			if (_disposed)
			{
				return;
			}
			_disposed = true;
			_tree.Disposals++;
			List<Exception> failures = new List<Exception>();
			while (_children.Count != 0)
			{
				try
				{
					_children[^1].DisposeBranch();
				}
				catch (AggregateException exception)
				{
					failures.AddRange(exception.InnerExceptions);
				}
			}

			try
			{
				_owned.Dispose();
			}
			catch (AggregateException exception)
			{
				failures.AddRange(exception.InnerExceptions);
			}
			finally
			{
				_instances.Clear();
				_bindings.Clear();
				_services.Clear();
				_generatedInjection.Clear();
				_entryPoints.Clear();
				_parent?._children.Remove(this);
				_parent = null;
				_tree.Disposals--;
				_tree = null;
			}
			if (failures.Count != 0)
			{
				throw new AggregateException("Scope cleanup failed after attempting all resources.", failures);
			}
		}

		internal void EnsureAlive()
		{
			_thread.EnsureOwnerThread();
			for (Container level = this; level != null; level = level._parent)
			{
				if (level._disposed)
				{
					throw new ObjectDisposedException(Name, $"Scope '{level.Name}' has been disposed.");
				}
			}
		}

		private bool IsAncestorOf(Container scope)
		{
			for (Container ancestor = scope; ancestor != null; ancestor = ancestor._parent)
			{
				if (ancestor == this)
				{
					return true;
				}
			}
			return false;
		}

		private InvalidOperationException Failure(string message)
		{
			InvalidOperationException error = new InvalidOperationException(message);
			AttachPath(error);
			return error;
		}

		private void AttachPath(Exception exception, List<(Container Scope, Registration Registration, bool Singleton)> path = null)
		{
			if (exception.Data.Contains(DependencyPathDataKey))
			{
				return;
			}
			StringBuilder chain = new System.Text.StringBuilder(Name);
			foreach ((Container Scope, Registration Registration, bool Singleton) frame in path ?? _tree.Frames)
			{
				chain.AppendLine().Append("  ").Append(frame.Registration.Implementation)
					.Append(" [").Append(frame.Registration.Lifetime).Append("] (").Append(frame.Scope.Name)
					.Append(')');
			}
			chain.AppendLine().Append("  ").Append(exception.Message);
			exception.Data[DependencyPathDataKey] = chain.ToString();
		}




		private sealed class Tree
		{
			internal readonly List<(Container Scope, Registration Registration, bool Singleton)> Frames = new();
			internal readonly ConditionalWeakTable<object, Ownership> Ownership = new();
			internal readonly ConditionalWeakTable<object, InjectionState> Injected = new();
			internal readonly Dictionary<Type, InjectionPlan> Plans = new();
			internal int Operations;
			internal int Disposals;
			internal bool IsBusy => Operations != 0 || Frames.Count != 0;
		}

		private sealed class Binding
		{
			internal Container Owner;
			internal Registration Registration;
			internal object Instance;
			internal Type Element;
			internal (Container Owner, Registration Registration)[] Members;
		}

		private sealed class Ownership
		{
			internal object Token;
			internal WeakReference<Registration> Registration;
			internal bool Borrowed;
		}
	}
}