using System;

namespace RD.DependencyInjection
{
	internal sealed class OwnerThreadGuard
	{
		private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;

		internal void EnsureOwnerThread()
		{
			if (Environment.CurrentManagedThreadId != _ownerThreadId)
			{
				throw new InvalidOperationException(
					$"This instance must be used from the thread that created it (managed thread {_ownerThreadId}).");
			}
		}
	}
}
