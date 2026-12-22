using System;
using UnityEngine;

namespace RD.DependencyInjection
{
	[DefaultExecutionOrder(ExecutionOrder)]
	[DisallowMultipleComponent]
	public class LifetimeScope : MonoBehaviour
	{
		private const int ExecutionOrder = -1000;
		private const string ChildScopeName = "Lifetime Scope";
		[SerializeField, Tooltip("Build this scope in Awake.")]
		private bool _autoBuild = true;
		[SerializeField, Tooltip("Parent scope in the same scene.")]
		private LifetimeScope _parent;
		[SerializeField, ParentType, Tooltip("Parent scope found by type among loaded scenes, for scopes in another scene. Used when Parent is empty.")]
		private string _parentType;
		[SerializeField, Tooltip("After Build, call [Inject] methods on every MonoBehaviour under this scope, stopping at nested scopes.")]
		private bool _injectHierarchy = true;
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
		internal string SerializedParentType => _parentType;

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

			// Created before any parent lookup, so Parent Type can name the project scope.
			LifetimeScope project = ReferenceEquals(parent, null) ? ProjectScope.For(this) : null;
			parent = parent ?? (_parent != null || string.IsNullOrWhiteSpace(_parentType) ? _parent : FindParentByType());
			if (!ReferenceEquals(parent, null) && parent == null)
			{
				throw new ObjectDisposedException(nameof(parent));
			}
			if (ReferenceEquals(parent, null))
			{
				parent = project;
			}
			_building = true;
			try
			{
				void ConfigureScope(ContainerBuilder builder)
				{
					builder.HierarchyRoot = transform;
					if (_injectHierarchy)
					{
						builder.Composed = scope => scope.InjectScopeHierarchy(transform);
					}
					Configure(builder);
					configure?.Invoke(builder);
				}

				Container built;
				if (parent != null)
				{
					built = (parent._container == null ? parent.Build() : parent.Container).CreateScope(ConfigureScope, name);
				}
				else
				{
					ContainerBuilder builder = new ContainerBuilder();
					ConfigureScope(builder);
					built = builder.Build(name);
				}
				built.SetDiagnosticsOwner(this);
				_container = built;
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

		private LifetimeScope FindParentByType()
		{
			if (string.IsNullOrWhiteSpace(_parentType))
			{
				return null;
			}
			Type type = Type.GetType(_parentType);
			if (type == null || !typeof(LifetimeScope).IsAssignableFrom(type))
			{
				throw new InvalidOperationException($"Parent type '{_parentType}' of '{name}' is not a LifetimeScope type.");
			}

			LifetimeScope found = null;
			foreach (LifetimeScope candidate in FindObjectsByType<LifetimeScope>(FindObjectsInactive.Exclude,
				FindObjectsSortMode.None))
			{
				if (candidate == this || candidate._closed || !type.IsInstanceOfType(candidate))
				{
					continue;
				}
				if (found != null)
				{
					throw new InvalidOperationException(
						$"Parent type '{type.Name}' of '{name}' matches '{found.name}' and '{candidate.name}'. Use a unique type or set Parent.");
				}
				found = candidate;
			}
			return found ? found : throw new InvalidOperationException(
				$"Parent '{type.Name}' of '{name}' is not loaded. Load its scene first, or turn off Auto Build and call Build(parent).");
		}

		private void Dispatch(Lifecycle phase) => _container?.RunEntryPoints(phase, _report);

		private void Report(Exception exception) => Debug.LogException(exception, this);
	}

	/// <summary>Marks the serialized parent type name of a LifetimeScope for its Editor dropdown.</summary>
	internal sealed class ParentTypeAttribute : PropertyAttribute
	{
	}
}
