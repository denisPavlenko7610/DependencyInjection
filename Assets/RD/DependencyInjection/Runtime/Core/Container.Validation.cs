using System;
using System.Collections.Generic;
using System.Text;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		private void Configure(List<Registration> registrations, Action<Container> composed)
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
				composed?.Invoke(this);
				return;
			}

			// Ancestors were validated when they were built. Their graphs change in this scope only when it shadows
			// or extends their services, so a purely additive scope validates its own registrations alone.
			bool reshapesAncestors = false;
			foreach (Registration registration in registrations)
			{
				reshapesAncestors |= registration.Override || registration.Collection;
			}
			List<Frame> path = new List<Frame>();
			HashSet<Frame> validated = new HashSet<Frame>();
			HashSet<ServiceKey> keys = new HashSet<ServiceKey>();
			for (Container level = this; level != null; level = reshapesAncestors ? level._parent : null)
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
			composed?.Invoke(this);
			InitializeEntryPoints();
		}

		private void Validate((Container Owner, Registration Registration) binding, bool singleton, List<Frame> path, HashSet<Frame> validated)
		{
			Registration registration = binding.Registration;
			Container scope = OwnerOf(binding);
			Frame frame = new Frame(scope, registration, singleton || registration.Lifetime == Lifetime.Singleton);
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
					if (IsSelf(parameter))
					{
						continue;
					}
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

		private static void CheckLifetime(Frame frame, bool singleton)
		{
			if (singleton && frame.Registration.Lifetime == Lifetime.Scoped)
			{
				throw new InvalidOperationException(
					$"Captive dependency: a Singleton cannot capture Scoped '{frame.Registration.Implementation}'."
				);
			}
		}

		private static void CheckCycle(List<Frame> path, Frame frame)
		{
			foreach (Frame candidate in path)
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

		private InvalidOperationException Failure(string message)
		{
			InvalidOperationException error = new InvalidOperationException(message);
			AttachPath(error);
			return error;
		}

		private void AttachPath(Exception exception, List<Frame> path = null)
		{
			if (exception.Data.Contains(DependencyPathDataKey))
			{
				return;
			}
			StringBuilder chain = new System.Text.StringBuilder(Name);
			foreach (Frame frame in path ?? _tree.Frames)
			{
				chain.AppendLine().Append("  ").Append(frame.Registration.Implementation)
					.Append(" [").Append(frame.Registration.Lifetime).Append("] (").Append(frame.Scope.Name)
					.Append(')');
			}
			chain.AppendLine().Append("  ").Append(exception.Message);
			exception.Data[DependencyPathDataKey] = chain.ToString();
		}
	}
}
