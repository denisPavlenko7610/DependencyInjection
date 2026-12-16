using System;

namespace RD.DependencyInjection.Demo
{
	public static class ProfileScopeExample
	{
		public static void Run()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(r => new ProfilePresenter(r.Resolve<ProfileState>()), Lifetime.Scoped);
			using Container application = builder.Build();
			using Container firstPlayer = application.CreateScope(player => player.RegisterFactory(_ => new ProfileState(), Lifetime.Scoped));
			ProfilePresenter first = firstPlayer.Resolve<ProfilePresenter>();
			using (Container secondPlayer = application.CreateScope(player => player.RegisterFactory(_ => new ProfileState(), Lifetime.Scoped)))
			{
				ProfilePresenter second = secondPlayer.Resolve<ProfilePresenter>();
				if (ReferenceEquals(first.State, second.State))
				{
					throw new InvalidOperationException("Independent profiles must have independent state.");
				}
			}

			firstPlayer.Dispose();
			if (first.State.SubscriberCount != 0)
			{
				throw new InvalidOperationException("Disposing a profile must release presenter subscriptions.");
			}

			try
			{
				firstPlayer.Resolve<ProfilePresenter>();
				throw new InvalidOperationException("A disposed scope accepted a resolve.");
			}
			catch (ObjectDisposedException)
			{
			}
		}

		public sealed class ProfileState
		{
			public event Action Changed;
			public int SubscriberCount => Changed?.GetInvocationList().Length ?? 0;
			public void NotifyChanged() => Changed?.Invoke();
		}

		public sealed class ProfilePresenter : IDisposable
		{
			public ProfilePresenter(ProfileState state)
			{
				State = state;
				State.Changed += Refresh;
			}

			public ProfileState State { get; }
			public int RefreshCount { get; private set; }
			public void Dispose() => State.Changed -= Refresh;
			private void Refresh() => RefreshCount++;
		}
	}
}
