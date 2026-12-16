using System;
using RD.DependencyInjection.Internal;
using UnityEngine;

namespace RD.DependencyInjection
{
	[DefaultExecutionOrder(ExecutionOrder)]
	[DisallowMultipleComponent]
	public class LifetimeScope : MonoBehaviour
	{
		private const int ExecutionOrder = -1000;
		private const string ChildScopeName = "Lifetime Scope";
		[SerializeField] private bool _autoBuild = true;
		[SerializeField] private LifetimeScope _parent;
		private Container _container;
		private bool _building;
		private bool _started;
		private bool _closed;
		private Action<Exception> _report;

		public Container Container
		{
			get
			{
				UnityThread.EnsureMainThread();
				Container scope = _container ?? throw new InvalidOperationException("LifetimeScope has not been built.");
				scope.EnsureAlive();
				return scope;
			}
		}

		internal Container BuiltContainer => _container;
		internal bool IsClosed => _closed;
		internal bool AutoBuild => _autoBuild;
		internal LifetimeScope SerializedParent => _parent;

		protected virtual void Configure(ContainerBuilder builder)
		{
		}

		protected virtual void Awake()
		{
			if (_autoBuild && _container == null)
			{
				Build();
			}
		}

		protected virtual void Start()
		{
			_started = true;
			Dispatch(Lifecycle.Start);
		}

		protected virtual void Update() => Dispatch(Lifecycle.Update);
		protected virtual void FixedUpdate() => Dispatch(Lifecycle.FixedUpdate);
		protected virtual void LateUpdate() => Dispatch(Lifecycle.LateUpdate);

		protected virtual void OnDestroy()
		{
			try
			{
				Close();
			}
			catch (Exception exception)
			{
				Report(exception);
			}
		}

		public Container Build(LifetimeScope parent = null, Action<ContainerBuilder> configure = null)
		{
			UnityThread.EnsureMainThread();
			if (_closed || this == null)
			{
				throw new ObjectDisposedException(nameof(LifetimeScope));
			}
			if (_building)
			{
				throw new InvalidOperationException($"Circular LifetimeScope parent relation at '{name}'.");
			}
			if (_container != null)
			{
				if (parent != null || configure != null)
				{
					throw new InvalidOperationException("LifetimeScope is already built.");
				}
				return Container;
			}

			parent = parent ?? _parent;
			if (!ReferenceEquals(parent, null) && parent == null)
			{
				throw new ObjectDisposedException(nameof(parent));
			}
			_building = true;
			try
			{
				void ConfigureScope(ContainerBuilder builder)
				{
					builder.HierarchyRoot = transform;
					Configure(builder);
					configure?.Invoke(builder);
				}

				if (parent != null)
				{
					_container = (parent._container == null ? parent.Build() : parent.Container).CreateScope(ConfigureScope, name);
				}
				else
				{
					ContainerBuilder builder = new ContainerBuilder();
					ConfigureScope(builder);
					_container = builder.Build(name);
				}
				_container.SetDiagnosticsOwner(this);
				_report = Report;
			}
			finally
			{
				_building = false;
			}

			if (_started)
			{
				Dispatch(Lifecycle.Start);
			}
			return Container;
		}

		public void Close()
		{
			UnityThread.EnsureMainThread();
			if (_building)
			{
				throw new InvalidOperationException("Cannot close a LifetimeScope during Build.");
			}
			try
			{
				_container?.Dispose();
			}
			finally
			{
				if (_container == null || _container.IsDisposed)
				{
					_closed = true;
					_container = null;
				}
			}
		}

		public LifetimeScope CreateChild(Action<ContainerBuilder> configure = null, string scopeName = ChildScopeName)
		{
			_ = Container;
			GameObject root = new GameObject(scopeName);
			root.SetActive(false);
			try
			{
				root.transform.SetParent(transform, false);
				LifetimeScope child = root.AddComponent<LifetimeScope>();
				child.Build(this, configure);
				root.SetActive(true);
				return child;
			}
			catch
			{
				UnityHierarchy.Destroy(root);
				throw;
			}
		}

		public T CreateChildFromPrefab<T>(T prefab, Transform parent = null, Action<ContainerBuilder> configure = null)
			where T : LifetimeScope
		{
			_ = Container;
			if (prefab == null)
			{
				throw new ArgumentNullException(nameof(prefab));
			}
			T child = UnityHierarchy.CloneInactive(prefab, parent ?? transform, out bool active);
			try
			{
				child.Build(this, configure);
				child.gameObject.SetActive(active);
				return child;
			}
			catch
			{
				UnityHierarchy.Destroy(child.gameObject);
				throw;
			}
		}

		private void Dispatch(Lifecycle phase) => _container?.RunEntryPoints(phase, _report);

		private void Report(Exception exception) => UnityLogger.LogException(exception, this);
	}
}
