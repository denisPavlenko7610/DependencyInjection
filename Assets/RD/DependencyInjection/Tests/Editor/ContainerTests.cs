using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using UnityEngine;

namespace RD.DependencyInjection.Tests
{
	public sealed class ContainerTests
	{
		[Test]
		public void ConstructorGraphAndAliasesShareOneScopedInstance()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Service>(Lifetime.Scoped).As<IService>().AsSelf();
			builder.Register<Consumer>(Lifetime.Scoped);
			using Container container = builder.Build();
			Assert.That(container.Resolve<Consumer>().Service, Is.SameAs(container.Resolve<IService>()));
			Assert.That(container.Resolve<Service>(), Is.SameAs(container.Resolve<IService>()));
		}

		[Test]
		public void ScopesSeparateScopedServicesAndShareRootSingletons()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Service>(Lifetime.Scoped);
			builder.Register<Singleton>(Lifetime.Singleton);
			builder.Register<Transient>(Lifetime.Transient);
			using Container root = builder.Build();
			using Container first = root.CreateScope();
			using Container second = root.CreateScope();
			Assert.That(first.Resolve<Service>(), Is.Not.SameAs(second.Resolve<Service>()));
			Assert.That(first.Resolve<Service>(), Is.Not.SameAs(root.Resolve<Service>()));
			Assert.That(first.Resolve<Singleton>(), Is.SameAs(root.Resolve<Singleton>()));
			Assert.That(first.Resolve<Transient>(), Is.Not.SameAs(first.Resolve<Transient>()));
		}

		[Test]
		public void ExternalInstanceRemainsExternallyOwned()
		{
			DisposableService service = new DisposableService();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterInstance(service).As<IService>();
			using (Container root = builder.Build())
			{
				using Container scope = root.CreateScope();
				Assert.That(scope.Resolve<IService>(), Is.SameAs(service));
			}
			Assert.That(service.Disposals, Is.Zero);
		}

		[Test]
		public void FactoryAliasesAndRepeatedResultsAreDisposedOnce()
		{
			DisposableService service = new DisposableService();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => service, Lifetime.Transient).As<IService>().AsSelf();
			using (Container root = builder.Build())
			{
				root.Resolve<IService>();
				root.Resolve<DisposableService>();
			}
			Assert.That(service.Disposals, Is.EqualTo(1));
		}

		[Test]
		public void ChildrenDisposeBeforeParentAndServicesInReverseCreationOrder()
		{
			List<string> order = new List<string>();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => new Tracked(order, "scoped"), Lifetime.Scoped);
			builder.RegisterFactory(_ => new OtherTracked(order, "singleton"), Lifetime.Singleton);
			Container root = builder.Build();
			Container child = root.CreateScope();
			child.Resolve<Tracked>();
			root.Resolve<OtherTracked>();
			root.Resolve<Tracked>();
			root.Dispose();
			root.Dispose();
			Assert.That(order, Is.EqualTo(new[] { "scoped", "scoped", "singleton" }));
			Assert.Throws<ObjectDisposedException>(() => child.Resolve<Tracked>());
		}

		[Test]
		public void CleanupAttemptsEveryResourceAfterFailure()
		{
			DisposableService service = new DisposableService();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => service, Lifetime.Scoped);
			builder.RegisterFactory(_ => new FailingDisposable(), Lifetime.Scoped);
			Container root = builder.Build();
			root.Resolve<DisposableService>();
			root.Resolve<FailingDisposable>();
			Assert.Throws<AggregateException>(() => root.Dispose());
			Assert.That(service.Disposals, Is.EqualTo(1));
			Assert.DoesNotThrow(() => root.Dispose());
		}

		[Test]
		public void MissingConstructorDependencyFailsAtBuild()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Consumer>(Lifetime.Scoped);
			StringAssert.Contains(
				nameof(IService),
				Assert.Throws<InvalidOperationException>(() => builder.Build()).Message
			);
		}

		[Test]
		public void ConstructorCycleFailsAtBuild()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<CycleA>(Lifetime.Scoped);
			builder.Register<CycleB>(Lifetime.Scoped);
			StringAssert.Contains("Circular", Assert.Throws<InvalidOperationException>(() => builder.Build()).Message);
		}

		[Test]
		public void DuplicateServiceFailsAtBuild()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Service>(Lifetime.Scoped).As<IService>().AsSelf();
			builder.Register<DisposableService>(Lifetime.Scoped).As<IService>();
			Assert.Throws<InvalidOperationException>(() => builder.Build());
		}

		[Test]
		public void AmbiguousConstructorRequiresFactory()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Ambiguous>(Lifetime.Scoped);
			Assert.Throws<InvalidOperationException>(() => builder.Build());
		}

		[Test]
		public void SingletonCannotCaptureScopedConstructorDependency()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Service>(Lifetime.Scoped).As<IService>().AsSelf();
			builder.Register<Consumer>(Lifetime.Singleton);
			Assert.Throws<InvalidOperationException>(() => builder.Build());
		}

		[Test]
		public void SingletonFactoryCannotCaptureAlreadyCachedScopedDependency()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Service>(Lifetime.Scoped).As<IService>().AsSelf();
			builder.RegisterFactory(r => new Consumer(r.Resolve<IService>()), Lifetime.Singleton);
			using Container root = builder.Build();
			root.Resolve<IService>();
			using Container child = root.CreateScope();
			Assert.Throws<InvalidOperationException>(() => child.Resolve<Consumer>());
		}

		[Test]
		public void SingletonFactoryResolvesTransientDependenciesFromRoot()
		{
			DisposableService service = new DisposableService();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => service, Lifetime.Transient).As<IService>().AsSelf();
			builder.RegisterFactory(r => new Consumer(r.Resolve<IService>()), Lifetime.Singleton);
			using Container root = builder.Build();
			using (Container child = root.CreateScope())
			{
				child.Resolve<Consumer>();
			}
			Assert.That(service.Disposals, Is.Zero);
			root.Dispose();
			Assert.That(service.Disposals, Is.EqualTo(1));
		}

		[Test]
		public void FailedFactoryCanBeRetriedAndDependenciesRemainOwned()
		{
			int attempts = 0;
			DisposableService dependency = new DisposableService();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => dependency, Lifetime.Scoped).As<IService>();
			builder.RegisterFactory(
				r =>
				{
					IService service = r.Resolve<IService>();
					if (++attempts == 1)
					{
						throw new ApplicationException("Temporary creation failure.");
					}
					return new Consumer(service);
				},
				Lifetime.Scoped
			);
			using Container root = builder.Build();
			Assert.Throws<ApplicationException>(() => root.Resolve<Consumer>());
			Assert.That(root.Resolve<Consumer>().Service, Is.SameAs(dependency));
			root.Dispose();
			Assert.That(dependency.Disposals, Is.EqualTo(1));
		}

		[Test]
		public void FactoryCycleAndReentrantDisposalAreRejected()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(r => r.Resolve<Service>(), Lifetime.Scoped);
			using Container root = builder.Build();
			Assert.Throws<InvalidOperationException>(() => root.Resolve<Service>());

			ContainerBuilder other = new ContainerBuilder();
			Container second = null;
			other.RegisterFactory(
				r =>
				{
					second.Dispose();
					return new Service();
				},
				Lifetime.Scoped
			);
			using Container owner = second = other.Build();
			Assert.Throws<InvalidOperationException>(() => second.Resolve<Service>());
		}

		[Test]
		public void NullFactoryResultIsRejected()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory<Service>(_ => null, Lifetime.Scoped);
			using Container root = builder.Build();
			Assert.Throws<InvalidOperationException>(() => root.Resolve<Service>());
		}

		[Test]
		public void ConstructorExceptionIsUnwrapped()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<FailingConstructor>(Lifetime.Scoped);
			using Container root = builder.Build();
			Assert.Throws<ApplicationException>(() => root.Resolve<FailingConstructor>());
		}

		[Test]
		public void BuilderAndRegistrationBecomeImmutableAfterBuild()
		{
			ContainerBuilder builder = new ContainerBuilder();
			RegistrationBuilder registration = builder.Register<Service>(Lifetime.Scoped);
			using Container root = builder.Build();
			Assert.Throws<InvalidOperationException>(() => builder.Build());
			Assert.Throws<InvalidOperationException>(() => builder.Register<Singleton>(Lifetime.Singleton));
			Assert.Throws<InvalidOperationException>(() => registration.As<IService>());
		}

		[Test]
#pragma warning disable CS0618 // Deprecated API stays covered until its removal in 2.0.
		public void GeneratedInjectionRemainsAvailableToChildScopesAfterBuild()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.UseGeneratedInjection<List<Service>>((resolver, target) =>
				{
					Service service = resolver.Resolve<Service>();
					return () => target.Add(service);
				}
			);
			using Container root = builder.Build();
			using Container child = root.CreateScope(local => local.Register<Service>(Lifetime.Scoped));
			List<Service> target = new List<Service>();

			child.Inject(target);

			Assert.That(target, Has.Count.EqualTo(1));
			Assert.That(target[0], Is.SameAs(child.Resolve<Service>()));
		}
#pragma warning restore CS0618

		[Test]
		public void InvalidConfigurationIsRejectedAtBoundary()
		{
			ContainerBuilder builder = new ContainerBuilder();
			Assert.Throws<ArgumentNullException>(() => builder.RegisterInstance<Service>(null));
			Assert.Throws<ArgumentNullException>(() => builder.RegisterFactory<Service>(null, Lifetime.Scoped));
			Assert.Throws<ArgumentOutOfRangeException>(() => builder.Register<Service>((Lifetime)100));
			Assert.Throws<ArgumentException>(() => builder.Register<IService>(Lifetime.Scoped));
			Assert.Throws<ArgumentException>(() => builder.Register<GameObject>(Lifetime.Scoped));
			Assert.Throws<ArgumentException>(() => builder.RegisterFactory<GameObject>(_ => null, Lifetime.Scoped));
			Assert.Throws<ArgumentException>(() => builder.Register<Service>(Lifetime.Scoped).As<IDisposable>());
		}

		[Test]
		public void OwnerThreadIsEnforced()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Service>(Lifetime.Scoped);
			using Container root = builder.Build();
			Exception resolveFailure = null;
			Exception disposeFailure = null;
			Thread thread = new Thread(() =>
				{
					try
					{
						root.Resolve<Service>();
					}
					catch (Exception exception)
					{
						resolveFailure = exception;
					}
					try
					{
						root.Dispose();
					}
					catch (Exception exception)
					{
						disposeFailure = exception;
					}
				}
			);
			thread.Start();
			thread.Join();
			Assert.That(resolveFailure, Is.TypeOf<InvalidOperationException>());
			Assert.That(disposeFailure, Is.TypeOf<InvalidOperationException>());
		}

		[Test]
		public void DestroyedUnityInstanceFailsWithoutTakingOwnership()
		{
			GameObject gameObject = new GameObject("External DI test owner");
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterInstance(gameObject);
			using Container root = builder.Build();
			Assert.That(root.Resolve<GameObject>(), Is.SameAs(gameObject));
			UnityEngine.Object.DestroyImmediate(gameObject);
			Assert.Throws<InvalidOperationException>(() => root.Resolve<GameObject>());
		}

		public interface IService { }
		public sealed class Service : IService { }
		public sealed class Singleton { }
		public sealed class Transient { }

		public sealed class Consumer
		{
			public Consumer(IService service)
			{
				Service = service;
			}

			public IService Service { get; }
		}

		public sealed class DisposableService : IService, IDisposable
		{
			public int Disposals { get; private set; }

			public void Dispose()
			{
				Disposals++;
			}
		}

		public class Tracked : IDisposable
		{
			private readonly List<string> _order;
			private readonly string _name;

			public Tracked(List<string> order, string name)
			{
				_order = order;
				_name = name;
			}

			public void Dispose()
			{
				_order.Add(_name);
			}
		}

		public sealed class OtherTracked : Tracked
		{
			public OtherTracked(List<string> order, string name) : base(order, name) { }
		}

		public sealed class FailingDisposable : IDisposable
		{
			public void Dispose()
			{
				throw new ApplicationException("Cleanup failure.");
			}
		}

		public sealed class CycleA
		{
			public CycleA(CycleB dependency) { }
		}

		public sealed class CycleB
		{
			public CycleB(CycleA dependency) { }
		}

		public sealed class Ambiguous
		{
			public Ambiguous() { }
			public Ambiguous(IService dependency) { }
		}

		public sealed class FailingConstructor
		{
			public FailingConstructor()
			{
				throw new ApplicationException("Constructor failure.");
			}
		}
	}
}
