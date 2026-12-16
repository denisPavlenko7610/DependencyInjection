using System.Linq;
using NUnit.Framework;

namespace RD.DependencyInjection.Tests
{
	public sealed class DiagnosticsSnapshotTests
	{
		[Test]
		public void SnapshotDescribesRegistrationsInstancesAndChildren()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<IClock, Clock>(Lifetime.Singleton).Keyed("main");
			builder.Register<Counter>(Lifetime.Scoped);
			builder.Register<Consumer>(Lifetime.Transient);
			using Container root = builder.Build("Application");
			using Container child = root.CreateScope(_ => { }, "Player");
			root.Resolve<IClock>("main");
			child.Resolve<Counter>();

			ScopeSnapshot snapshot = root.Snapshot(null);
			Assert.That(snapshot.Name, Is.EqualTo("Application"));
			Assert.That(snapshot.Registrations.Select(r => r.Implementation),
				Is.EquivalentTo(new[] { typeof(Clock), typeof(Counter), typeof(Consumer) }));

			RegistrationSnapshot clock = snapshot.Registrations.Single(r => r.Implementation == typeof(Clock));
			Assert.That(clock.Key, Is.EqualTo("main"));
			Assert.That(clock.Exposes(typeof(IClock), "main"), Is.True);
			Assert.That(clock.Exposes(typeof(IClock), null), Is.False);
			Assert.That(clock.Instances, Has.Count.EqualTo(1));

			RegistrationSnapshot consumer = snapshot.Registrations.Single(r => r.Implementation == typeof(Consumer));
			Assert.That(consumer.Dependencies.Single().Type, Is.EqualTo(typeof(Counter)));
			Assert.That(consumer.Source, Is.EqualTo(RegistrationSource.Constructor));

			ScopeSnapshot player = snapshot.Children.Single();
			Assert.That(player.Path, Is.EqualTo("Application / Player"));
			Assert.That(player.Registrations, Is.Empty);
			Assert.That(player.InheritedInstances.Single().RuntimeType, Is.EqualTo(typeof(Counter)));
			Assert.That(snapshot.Registrations.Single(r => r.Implementation == typeof(Counter)).Instances, Is.Empty);
		}

		[Test]
		public void CaptureSnapshotsListsActiveRootsOnly()
		{
			Container root = new ContainerBuilder().Build("DiagnosticsRoot");
			Assert.That(Container.CaptureSnapshots().Any(s => s.Id == root.DiagnosticsId), Is.True);
			root.Dispose();
			Assert.That(Container.CaptureSnapshots().Any(s => s.Id == root.DiagnosticsId), Is.False);
		}

		private interface IClock
		{
		}

		private sealed class Clock : IClock
		{
		}

		private sealed class Counter
		{
		}

		private sealed class Consumer
		{
			public Consumer(Counter counter) => Counter = counter;
			public Counter Counter { get; }
		}
	}
}
