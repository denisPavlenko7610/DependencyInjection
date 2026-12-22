using System;
using System.Collections.Generic;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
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
			try
			{
				CancelEntryPoints();
			}
			catch (AggregateException exception)
			{
				failures.AddRange(exception.InnerExceptions);
			}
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
				DisposeOwned(failures);
			}
			finally
			{
				_instances.Clear();
				_bindings.Clear();
				_services.Clear();
				_generatedInjection.Clear();
				ReleaseEntryPoints();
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

		// Newest first, attempting every resource even when one of them throws.
		private void DisposeOwned(List<Exception> failures)
		{
			IDisposable[] owned = _owned.ToArray();
			_owned.Clear();
			for (int index = owned.Length - 1; index >= 0; index--)
			{
				try
				{
					owned[index].Dispose();
				}
				catch (Exception exception)
				{
					failures.Add(exception);
				}
			}
		}

		internal void EnsureAlive()
		{
			_thread.EnsureOwnerThread();
			// Children are disposed before their parent, so ancestors need checking only while a disposal is running.
			if (_disposed || _tree.Disposals != 0)
			{
				ThrowIfClosed();
			}
		}

		private void ThrowIfClosed()
		{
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
	}
}
