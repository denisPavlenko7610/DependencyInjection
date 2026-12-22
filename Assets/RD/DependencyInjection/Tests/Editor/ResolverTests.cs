using System;
using NUnit.Framework;

namespace RD.DependencyInjection.Tests
{
	public sealed class ResolverTests
	{
		[Test]
		public void EveryScopeProvidesItselfAndSingletonsReceiveTheirOwner()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<SingletonHolder>(Lifetime.Singleton);
			using Container root = builder.Build();
			using Container child = root.CreateScope(local => local.Register<ScopedHolder>(Lifetime.Scoped));

			IObjectResolver singletonResolver = child.Resolve<SingletonHolder>().Resolver;
			Assert.That(singletonResolver.Resolve<IObjectResolver>(), Is.SameAs(singletonResolver));
			Assert.That(child.Resolve<ScopedHolder>().Resolver, Is.SameAs(child));
			Assert.That(child.Resolve<IObjectResolver>(), Is.SameAs(child));
			Assert.That(child.IsRegistered<IObjectResolver>(), Is.True);
			Assert.That(child.IsRegistered<IObjectResolver>("key"), Is.False);
		}

		[Test]
		public void KeptSingletonResolverRejectsScopedDependencies()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Dependency>(Lifetime.Scoped);
			builder.Register<SingletonHolder>(Lifetime.Singleton);
			using Container root = builder.Build();
			root.Resolve<Dependency>();
			IObjectResolver resolver = root.Resolve<SingletonHolder>().Resolver;

			Assert.Throws<InvalidOperationException>(() => resolver.Resolve<Dependency>());
			Assert.Throws<InvalidOperationException>(() => resolver.TryResolve(out Dependency _));
			Assert.Throws<InvalidOperationException>(() => resolver.Inject(new Receiver()));
			using Container child = resolver.CreateScope();
			Assert.That(child.Resolve<Dependency>(), Is.Not.Null);
		}

		[Test]
		public void InvalidInjectionMethodReportsItsScope()
		{
			using Container root = new ContainerBuilder().Build("Named");
			InvalidOperationException error =
				Assert.Throws<InvalidOperationException>(() => root.Inject(new StaticReceiver()));
			Assert.That(error.Message, Does.Contain("Named").And.Contain(nameof(StaticReceiver)));
		}

		[Test]
		public void ResolverCannotBeRegistered()
		{
			ContainerBuilder builder = new ContainerBuilder();
			Assert.Throws<ArgumentException>(() =>
				builder.RegisterFactory<IObjectResolver>(resolver => resolver, Lifetime.Singleton));
			Assert.Throws<ArgumentException>(() => builder.Register<FakeResolver>(Lifetime.Singleton).As<IObjectResolver>());
		}

		[Test]
		public void FactoryResolverInjectsAndCreatesScopes()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Dependency>(Lifetime.Singleton);
			builder.RegisterFactory(resolver =>
			{
				Receiver receiver = new Receiver();
				resolver.Inject(receiver);
				return receiver;
			}, Lifetime.Transient);
			using Container root = builder.Build();

			Assert.That(root.Resolve<Receiver>().Dependency, Is.SameAs(root.Resolve<Dependency>()));
			using Container child = root.Resolve<IObjectResolver>().CreateScope(name: "Child");
			Assert.That(child.Resolve<Dependency>(), Is.SameAs(root.Resolve<Dependency>()));
		}

		[Test]
		public void AdditiveChildScopesStillValidateTheirOwnGraph()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Dependency>(Lifetime.Scoped);
			using Container root = builder.Build();
			Assert.Throws<InvalidOperationException>(() =>
				root.CreateScope(local => local.Register<NeedsMissing>(Lifetime.Scoped)));
			using Container child = root.CreateScope(local => local.Register<ScopedHolder>(Lifetime.Scoped));
			Assert.That(child.Resolve<Dependency>(), Is.Not.SameAs(root.Resolve<Dependency>()));
		}

		public sealed class SingletonHolder
		{
			public SingletonHolder(IObjectResolver resolver) => Resolver = resolver;
			public IObjectResolver Resolver { get; }
		}

		public sealed class ScopedHolder
		{
			public ScopedHolder(IObjectResolver resolver) => Resolver = resolver;
			public IObjectResolver Resolver { get; }
		}

		public sealed class Dependency { }

		public sealed class NeedsMissing
		{
			public NeedsMissing(Receiver missing) { }
		}

		public sealed class Receiver
		{
			public Dependency Dependency { get; private set; }

			[Inject]
			private void Construct(Dependency dependency) => Dependency = dependency;
		}

		public sealed class StaticReceiver
		{
			[Inject]
			private static void Construct() { }
		}

		public sealed class FakeResolver : IObjectResolver
		{
			public T Resolve<T>(object key = null) => throw new NotSupportedException();
			public object Resolve(Type serviceType, object key = null) => throw new NotSupportedException();
			public bool TryResolve<T>(out T value, object key = null) => throw new NotSupportedException();
			public bool TryResolve(Type serviceType, out object value, object key = null) => throw new NotSupportedException();
			public bool IsRegistered<T>(object key = null) => false;
			public bool IsRegistered(Type serviceType, object key = null) => false;
		}
	}
}
