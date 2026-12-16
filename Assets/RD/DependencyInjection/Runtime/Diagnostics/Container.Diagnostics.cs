#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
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
}
#endif
