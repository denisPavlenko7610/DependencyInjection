using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NUnit.Framework;

namespace RD.DependencyInjection.Tests
{
	public sealed class ScopeGraphTests
	{
		[Test]
		public void OverridesApplyToScopedGraphAndSingletonUsesItsOwner()
		{
			ContainerBuilder builder = new ContainerBuilder();
			Settings parentSettings = new Settings();
			Settings childSettings = new Settings();
			builder.RegisterInstance(parentSettings);
			builder.Register<SingletonConsumer>(Lifetime.Singleton);
			builder.Register<ScopedConsumer>(Lifetime.Scoped);
			using Container root = builder.Build("Application");
			Assert.Throws<InvalidOperationException>(() => root.CreateScope(b => b.RegisterInstance(childSettings)));
			using Container child = root.CreateScope(b =>
			{
				b.RegisterInstance(childSettings).Override();
				b.Register<ChildSingleton>(Lifetime.Singleton);
			}, "Player");
			using Container sibling = root.CreateScope();
			using Container grandchild = child.CreateScope();
			Assert.That(grandchild.Resolve<SingletonConsumer>().Settings, Is.SameAs(parentSettings));
			Assert.That(grandchild.Resolve<ScopedConsumer>().Settings, Is.SameAs(childSettings));
			Assert.That(grandchild.Resolve<ChildSingleton>(), Is.SameAs(child.Resolve<ChildSingleton>()));
			Assert.That(grandchild.Resolve<ChildSingleton>().Settings, Is.SameAs(childSettings));
			Assert.That(root.TryResolve<ChildSingleton>(out _), Is.False);
			Assert.That(sibling.Resolve<ScopedConsumer>().Settings, Is.SameAs(parentSettings));
		}

		[Test]
		public void CollectionsMergeAndKeyedDependenciesAreIndependent()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<IService, First>(Lifetime.Scoped);
			builder.Register<IService, First>(Lifetime.Scoped).Keyed(Choice.First);
			builder.Register<Selected>(Lifetime.Scoped);
			using Container root = builder.Build();
			using Container child = root.CreateScope(b => b.Register<IService, Second>(Lifetime.Scoped).IntoCollection());
			IReadOnlyList<IService> ordered = child.Resolve<IReadOnlyList<IService>>();
			Assert.That(ordered[0], Is.TypeOf<First>());
			Assert.That(ordered[1], Is.TypeOf<Second>());
			IService[] array = child.Resolve<IService[]>();
			Assert.That(child.Resolve<IEnumerable<IService>>(), Is.EqualTo(array));
			Assert.That(child.Resolve<Selected>().Service, Is.SameAs(child.Resolve<IService>(Choice.First)));
			Assert.That(child.Resolve<Selected>().Service, Is.Not.SameAs(array[0]));
			Assert.Throws<InvalidOperationException>(() => child.TryResolve<IService>(out _));
			Assert.That(child.Resolve<Settings[]>(), Is.Empty);
			Assert.That(child.IsRegistered<Second>(), Is.False);
		}

		[Test]
		public void OpenGenericsShareAliasesAndValidateConstraints()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register(typeof(IRepository<>), typeof(Repository<>), Lifetime.Scoped)
				.As(typeof(IRepository<>)).AsSelf();
			using Container root = builder.Build();
			using Container child = root.CreateScope();
			Assert.That(child.Resolve<IRepository<string>>(), Is.SameAs(child.Resolve<Repository<string>>()));
			Assert.That(root.Resolve<IRepository<string>>(), Is.Not.SameAs(child.Resolve<IRepository<string>>()));
			Assert.That(child.Resolve<IRepository<object>>(), Is.Not.SameAs(child.Resolve<IRepository<string>>()));
			StringAssert.Contains("generic constraints", Assert.Throws<InvalidOperationException>(
				() => child.Resolve<IRepository<int>>()).Message);
		}

		[Test]
		public void FailedEagerBuildAndOwnershipConflictsPreserveSingleOwner()
		{
			Resource resource = new Resource();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => resource, Lifetime.Scoped);
			using Container root = builder.Build();
			using Container first = root.CreateScope();
			using Container second = root.CreateScope();
			Assert.That(first.Resolve<Resource>(), Is.SameAs(resource));
			Assert.Throws<InvalidOperationException>(() => second.Resolve<Resource>());
			first.Dispose();
			Assert.Throws<InvalidOperationException>(() => second.Resolve<Resource>());
			Assert.That(resource.Disposals, Is.EqualTo(1));

			Resource another = new Resource();
			Assert.Throws<ApplicationException>(() => root.CreateScope(b =>
			{
				b.RegisterFactory(_ => another, Lifetime.Scoped).Override().NonLazy();
				b.RegisterFactory<Settings>(_ => throw new ApplicationException(), Lifetime.Singleton).NonLazy();
			}));
			Assert.That(another.Disposals, Is.EqualTo(1));
		}

		[Test]
		public void FactoryResultIsCallerOwnedAndFactoryCannotOutliveScope()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => new Settings(), Lifetime.Scoped);
			builder.RegisterFactory<int, Resource>(r => _ =>
			{
				r.Resolve<Settings>();
				return new Resource();
			}, Lifetime.Scoped);
			using Container root = builder.Build();
			Func<int, Resource> factory = root.Resolve<Func<int, Resource>>();
			using Resource result = factory(10);
			root.Dispose();
			Assert.That(result.Disposals, Is.Zero);
			Assert.Throws<ObjectDisposedException>(() => factory(11));
		}

		[Test]
		public void MethodsResolveAllArgumentsBeforeInvocationAndOverridesRunOnce()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterInstance(new Settings());
			using Container root = builder.Build();
			Receiver receiver = new Receiver();
			root.Inject(receiver);
			root.Inject(receiver);
			Assert.That(receiver.Calls, Is.EqualTo(new[] { "derived", "last" }));
			root.Inject(receiver, reinject: true);
			Assert.That(receiver.Calls, Has.Count.EqualTo(4));
			MissingReceiver invalid = new MissingReceiver();
			Assert.Throws<InvalidOperationException>(() => root.Inject(invalid));
			Assert.That(invalid.Calls, Is.Empty);
		}

		[Test]
		public void CachedScopedCollectionCannotBeCapturedThroughTransient()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<IService, First>(Lifetime.Scoped);
			builder.RegisterFactory(r => r.Resolve<IService[]>()[0] as First, Lifetime.Transient).AsSelf();
			builder.RegisterFactory(r => new Settings(r.Resolve<First>()), Lifetime.Singleton);
			using Container root = builder.Build("Application");
			root.Resolve<IService>();
			Exception error = Assert.Throws<InvalidOperationException>(() => root.Resolve<Settings>());
			string path = (string)error.Data[Container.DependencyPathDataKey];
			StringAssert.Contains("Application", path);
			StringAssert.Contains(nameof(Settings), path);
			StringAssert.Contains(nameof(First), path);
			StringAssert.Contains("Captive dependency", path);
		}

		[Test]
		public void ReentrantDisposeIsSafeAndAncestorBlocksRemainingChildren()
		{
			ContainerBuilder builder = new ContainerBuilder();
			using Container root = builder.Build();
			using Container sibling = root.CreateScope();
			Container child = null;
			child = root.CreateScope(b => b.RegisterFactory(_ => new Resource(() =>
			{
				root.Dispose();
				child.Dispose();
				Assert.Throws<ObjectDisposedException>(() => sibling.Resolve<Settings>());
				Assert.Throws<ObjectDisposedException>(() => sibling.CreateScope());
			}), Lifetime.Scoped).NonLazy());
			root.Dispose();
			Assert.That(sibling.IsDisposed && child.IsDisposed, Is.True);
		}

		[Test]
		public void InvalidDisposableFactoryResultStillBelongsToItsScope()
		{
			Resource invalid = new Resource();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(typeof(First), _ => invalid, Lifetime.Scoped);
			Container scope = builder.Build();
			StringAssert.Contains("Invalid factory result", Assert.Throws<InvalidOperationException>(
				() => scope.Resolve<First>()).Message);
			scope.Dispose();
			Assert.That(invalid.Disposals, Is.EqualTo(1));
		}

		[Test]
		public void DisposedChildReleasesBorrowedObjectsAndItsParentReleasesTheChild()
		{
			using Container root = new ContainerBuilder().Build();
			(WeakReference child, WeakReference borrowed) = CloseChild(root);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Assert.That(child.IsAlive, Is.False);
			Assert.That(borrowed.IsAlive, Is.False);
			GC.KeepAlive(root);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static (WeakReference Child, WeakReference Borrowed) CloseChild(Container parent)
		{
			Settings borrowed = new Settings();
			Container child = parent.CreateScope(b =>
			{
				b.RegisterInstance(borrowed);
				b.RegisterFactory(_ => new ScopedConsumer(borrowed), Lifetime.Scoped);
			});
			child.Resolve<ScopedConsumer>();
			child.Dispose();
			return (new WeakReference(child), new WeakReference(borrowed));
		}

		[Test]
		public void DeferredSingletonFactoryStillRejectsCachedScopedDependencies()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => new Settings(), Lifetime.Scoped);
			builder.RegisterFactory<int, ScopedConsumer>(r => _ => new ScopedConsumer(r.Resolve<Settings>()),
				Lifetime.Singleton);
			using Container root = builder.Build();
			root.Resolve<Settings>();
			Func<int, ScopedConsumer> create = root.Resolve<Func<int, ScopedConsumer>>();
			StringAssert.Contains("Captive dependency", Assert.Throws<InvalidOperationException>(() => create(1)).Message);
		}

		public enum Choice { First }
		public interface IService { }
		public sealed class First : IService { }
		public sealed class Second : IService { }
		public interface IRepository<T> { }
		public sealed class Repository<T> : IRepository<T> where T : class { }

		public sealed class Settings
		{
			public Settings() { }
			public Settings(First first) { }
		}

		public sealed class SingletonConsumer
		{
			public SingletonConsumer(Settings settings) => Settings = settings;
			public Settings Settings { get; }
		}

		public sealed class ScopedConsumer
		{
			public ScopedConsumer(Settings settings) => Settings = settings;
			public Settings Settings { get; }
		}

		public sealed class ChildSingleton
		{
			public ChildSingleton(Settings settings) => Settings = settings;
			public Settings Settings { get; }
		}

		public sealed class Selected
		{
			public Selected() { }
			[Inject]
			private Selected([InjectKey(Choice.First)] IService service) => Service = service;
			public IService Service { get; }
		}

		public class BaseReceiver
		{
			public readonly List<string> Calls = new();
			[Inject]
			protected virtual void Receive(Settings settings) => Calls.Add("base");
		}

		public sealed class Receiver : BaseReceiver
		{
			[Inject]
			protected override void Receive(Settings settings) => Calls.Add("derived");
			[Inject]
			private void Last() => Calls.Add("last");
		}

		public sealed class MissingReceiver : BaseReceiver
		{
			[Inject]
			private void Missing(First first) { }
		}

		public sealed class Resource : IDisposable
		{
			private readonly Action _dispose;
			public Resource(Action dispose = null) => _dispose = dispose;
			public int Disposals { get; private set; }

			public void Dispose()
			{
				Disposals++;
				_dispose?.Invoke();
			}
		}
	}
}
