using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

		private readonly List<IDisposable> _owned = new();

		private Container _parent;

		private Tree _tree;

		private FactoryResolver _singletonResolver;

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
			Dictionary<Type, Func<IObjectResolver, object, Action>> generated, Action<Container> composed)
		{
			Container scope = new Container(parent, name) { _generatedInjection = generated };
			parent?._children.Add(scope);
			try
			{
				scope._tree.Operations++;
				try
				{
					scope.Configure(registrations, composed);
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

		/// <summary>One step of a resolution path: what is being built, where, and whether a Singleton needs it.</summary>
		private readonly struct Frame : IEquatable<Frame>
		{
			internal readonly Container Scope;
			internal readonly Registration Registration;
			internal readonly bool Singleton;

			internal Frame(Container scope, Registration registration, bool singleton)
			{
				Scope = scope;
				Registration = registration;
				Singleton = singleton;
			}

			public bool Equals(Frame other) =>
				Scope == other.Scope && Registration == other.Registration && Singleton == other.Singleton;

			public override bool Equals(object value) => value is Frame other && Equals(other);
			public override int GetHashCode() => HashCode.Combine(Scope, Registration, Singleton);
		}

		private sealed class Tree
		{
			internal readonly List<Frame> Frames = new();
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
