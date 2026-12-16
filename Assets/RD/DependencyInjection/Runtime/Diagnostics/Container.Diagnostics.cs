#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

[assembly: InternalsVisibleTo("RD.DependencyInjection.Editor")]
[assembly: InternalsVisibleTo("RD.DependencyInjection.Tests")]
[assembly: InternalsVisibleTo("RD.RepoTools.Editor")]

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		private static int _nextDiagnosticsId;
		internal readonly int DiagnosticsId = ++_nextDiagnosticsId;
		internal UnityEngine.Object DiagnosticsOwner { get; private set; }

		private static partial class EditorDiagnostics
		{
			internal static List<WeakReference<Container>> Scopes = new();

			[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
			private static void ResetStatics() => Scopes = new();
		}

		partial void RegisterDiagnostics()
		{
			if (UnityThread.IsMainThread && _parent == null)
			{
				PruneDiagnostics();
				EditorDiagnostics.Scopes.Add(new WeakReference<Container>(this));
			}
		}

		partial void AttachDiagnosticsOwner(UnityEngine.Object owner) => DiagnosticsOwner = owner;

		public static string CaptureActiveScopes()
		{
			UnityThread.EnsureMainThread();
			PruneDiagnostics();
			StringBuilder output = new StringBuilder();
			foreach (WeakReference<Container> weak in EditorDiagnostics.Scopes)
			{
				if (weak.TryGetTarget(out Container scope))
				{
					scope.Describe(output, 0);
				}
			}
			return output.ToString();
		}

		/// <summary>Structured Editor snapshot of every active root scope and its descendants.</summary>
		internal static List<ScopeSnapshot> CaptureSnapshots()
		{
			UnityThread.EnsureMainThread();
			PruneDiagnostics();
			List<ScopeSnapshot> roots = new List<ScopeSnapshot>();
			foreach (WeakReference<Container> weak in EditorDiagnostics.Scopes)
			{
				if (weak.TryGetTarget(out Container scope) && !scope._disposed)
				{
					roots.Add(scope.Snapshot(null));
				}
			}
			return roots;
		}

		/// <summary>Structured Editor snapshot of this scope and its descendants.</summary>
		internal ScopeSnapshot Snapshot(ScopeSnapshot parent)
		{
			ScopeSnapshot snapshot = new ScopeSnapshot(DiagnosticsId, Name, parent, DiagnosticsOwner, _owned.Count);
			Dictionary<Registration, RegistrationSnapshot> local = new Dictionary<Registration, RegistrationSnapshot>();
			foreach (List<Registration> registrations in _services.Values)
			{
				foreach (Registration registration in registrations)
				{
					if (!local.ContainsKey(registration))
					{
						RegistrationSnapshot entry = new RegistrationSnapshot(registration);
						local.Add(registration, entry);
						snapshot.Registrations.Add(entry);
					}
				}
			}

			foreach ((Registration registration, object instance) in _instances)
			{
				InstanceSnapshot cached = new InstanceSnapshot(registration.Implementation, instance);
				if (local.TryGetValue(registration, out RegistrationSnapshot entry))
				{
					entry.Instances.Add(cached);
					continue;
				}
				bool closed = false;
				foreach ((Registration open, RegistrationSnapshot openEntry) in local)
				{
					if (open.Closed != null && open.Closed.ContainsValue(registration))
					{
						openEntry.Instances.Add(cached);
						closed = true;
						break;
					}
				}
				if (!closed)
				{
					snapshot.InheritedInstances.Add(cached);
				}
			}

			foreach (Container child in _children)
			{
				if (!child._disposed)
				{
					snapshot.Children.Add(child.Snapshot(snapshot));
				}
			}
			return snapshot;
		}

		private static void PruneDiagnostics()
		{
			EditorDiagnostics.Scopes.RemoveAll(weak => !weak.TryGetTarget(out Container scope) || scope._disposed);
		}

		private void Describe(StringBuilder output, int indent)
		{
			output.Append(' ', indent).AppendLine(Name);
			foreach ((ServiceKey key, List<Registration> registrations) in _services)
			{
				foreach (Registration registration in registrations)
				{
					output.Append(' ', indent + 2).Append(key).Append(" → ").Append(registration.Implementation)
						.Append(" [").Append(registration.Lifetime).AppendLine("]");
					if (registration.Dependencies != null)
					{
						foreach (ServiceKey dependency in registration.Dependencies)
						{
							output.Append(' ', indent + 4).Append("requires ").AppendLine(dependency.ToString());
						}
					}
				}
			}
			output.Append(' ', indent + 2).Append("Owned resources: ").AppendLine(_owned.Count.ToString());
			foreach ((Registration registration, object instance) in _instances)
			{
				output.Append(' ', indent + 2).Append("Cached: ").Append(registration.Implementation)
					.Append(" → ").AppendLine(instance is UnityEngine.Object unityObject && unityObject == null
						? "destroyed" : instance.GetType().ToString());
			}
			foreach (Container child in _children)
			{
				child.Describe(output, indent + 2);
			}
		}
	}

	internal enum RegistrationSource
	{
		Constructor,
		Factory,
		Generated,
		Instance,
		Component,
		UnityFactory,
	}

	/// <summary>Immutable Editor view of one scope. Holds no managed service instances.</summary>
	internal sealed class ScopeSnapshot
	{
		internal readonly int Id;
		internal readonly string Name;
		internal readonly ScopeSnapshot Parent;
		internal readonly UnityEngine.Object Owner;
		internal readonly int OwnedResources;
		internal readonly List<RegistrationSnapshot> Registrations = new();
		internal readonly List<InstanceSnapshot> InheritedInstances = new();
		internal readonly List<ScopeSnapshot> Children = new();

		internal ScopeSnapshot(int id, string name, ScopeSnapshot parent, UnityEngine.Object owner, int ownedResources)
		{
			Id = id;
			Name = name;
			Parent = parent;
			Owner = owner;
			OwnedResources = ownedResources;
		}

		internal int Depth => Parent == null ? 0 : Parent.Depth + 1;

		internal int CachedCount
		{
			get
			{
				int count = InheritedInstances.Count;
				foreach (RegistrationSnapshot registration in Registrations)
				{
					count += registration.Instances.Count;
				}
				return count;
			}
		}

		internal string Path => Parent == null ? Name : $"{Parent.Path} / {Name}";
	}

	internal sealed class RegistrationSnapshot
	{
		internal readonly Type Implementation;
		internal readonly Lifetime Lifetime;
		internal readonly Type[] Services;
		internal readonly object Key;
		internal readonly bool Override;
		internal readonly bool Collection;
		internal readonly bool Eager;
		internal readonly bool EntryPoint;
		internal readonly bool OpenGeneric;
		internal readonly RegistrationSource Source;
		internal readonly (Type Type, object Key)[] Dependencies;
		internal readonly List<InstanceSnapshot> Instances = new();

		internal RegistrationSnapshot(Registration registration)
		{
			Implementation = registration.Implementation;
			Lifetime = registration.Lifetime;
			Services = registration.Services;
			Key = registration.Key;
			Override = registration.Override;
			Collection = registration.Collection;
			Eager = registration.Eager;
			EntryPoint = registration.EntryPoint;
			OpenGeneric = registration.Implementation.IsGenericTypeDefinition;
			Source = registration.Borrowed != null
				? registration.Unity ? RegistrationSource.Component : RegistrationSource.Instance
				: registration.GeneratedDependencies != null ? RegistrationSource.Generated
				: registration.Factory != null ? registration.Unity ? RegistrationSource.UnityFactory : RegistrationSource.Factory
				: RegistrationSource.Constructor;
			ServiceKey[] dependencies = registration.Dependencies ?? Array.Empty<ServiceKey>();
			Dependencies = new (Type, object)[dependencies.Length];
			for (int index = 0; index < dependencies.Length; index++)
			{
				Dependencies[index] = (dependencies[index].Type, dependencies[index].Key);
			}
		}

		internal bool Exposes(Type service, object key)
		{
			if (!Equals(Key, key))
			{
				return false;
			}
			foreach (Type exposed in Services)
			{
				if (exposed == service
					|| exposed.IsGenericTypeDefinition && service.IsGenericType && service.GetGenericTypeDefinition() == exposed)
				{
					return true;
				}
			}
			return false;
		}
	}

	internal readonly struct InstanceSnapshot
	{
		internal readonly Type Registration;
		internal readonly Type RuntimeType;
		internal readonly UnityEngine.Object UnityObject;
		internal readonly bool Destroyed;

		internal InstanceSnapshot(Type registration, object instance)
		{
			Registration = registration;
			RuntimeType = instance?.GetType();
			UnityObject = instance as UnityEngine.Object;
			Destroyed = instance is UnityEngine.Object unityObject && unityObject == null;
		}
	}
}
#endif
