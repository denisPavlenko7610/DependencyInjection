using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace RD.DependencyInjection.Tests
{
	public sealed class BuilderFeatureTests
	{
		[Test]
		public void ParametersMatchByTypeOrNameAndTheRestIsResolved()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Dependency>(Lifetime.Singleton);
			builder.Register<Connection>(Lifetime.Singleton).WithParameter("host", "local").WithParameter(80);
			using Container root = builder.Build();

			Connection connection = root.Resolve<Connection>();
			Assert.That(connection.Host, Is.EqualTo("local"));
			Assert.That(connection.Port, Is.EqualTo(80));
			Assert.That(connection.Dependency, Is.SameAs(root.Resolve<Dependency>()));
		}

		[Test]
		public void ParametersApplyToClosedOpenGenerics()
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register(typeof(Named<>), Lifetime.Singleton).WithParameter("name");
			using Container root = builder.Build();

			Assert.That(root.Resolve<Named<int>>().Name, Is.EqualTo("name"));
		}

		[TestCase("missing")]
		[TestCase("ambiguous")]
		[TestCase("type")]
		public void InvalidParameterFailsBuild(string kind)
		{
			ContainerBuilder builder = new ContainerBuilder();
			builder.Register<Dependency>(Lifetime.Singleton);
			RegistrationBuilder registration = builder.Register<Pair>(Lifetime.Singleton);
			if (kind == "missing")
			{
				registration.WithParameter("nothing", 1);
			}
			else if (kind == "ambiguous")
			{
				registration.WithParameter("value");
			}
			else
			{
				registration.WithParameter("first", 1);
			}

			Assert.Throws<InvalidOperationException>(() => builder.Build());
		}

		[Test]
		public void ParametersAreRejectedForFactories()
		{
			ContainerBuilder builder = new ContainerBuilder();
			RegistrationBuilder registration = builder.RegisterFactory(_ => new Dependency(), Lifetime.Singleton);

			Assert.Throws<InvalidOperationException>(() => registration.WithParameter(1));
		}

		[Test]
		public void BuildCallbacksRunInOrderBeforeInitialize()
		{
			List<string> order = new List<string>();
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterInstance(order);
			builder.RegisterEntryPoint<Initialized>();
			builder.RegisterBuildCallback(resolver => resolver.Resolve<List<string>>().Add("first"));
			builder.RegisterBuildCallback(_ => order.Add("second"));
			using Container root = builder.Build();

			Assert.That(order, Is.EqualTo(new[] { "first", "second", "initialize" }));
		}

		[Test]
		public void FailingBuildCallbackFailsBuildAndReleasesTheScope()
		{
			Resource resource = null;
			ContainerBuilder builder = new ContainerBuilder();
			builder.RegisterFactory(_ => resource = new Resource(), Lifetime.Singleton);
			builder.RegisterBuildCallback(resolver =>
			{
				resolver.Resolve<Resource>();
				throw new ApplicationException("Callback failure.");
			});

			Assert.Throws<ApplicationException>(() => builder.Build());
			Assert.That(resource.Disposed, Is.True);
		}

		public sealed class Dependency { }

		public sealed class Connection
		{
			public Connection(Dependency dependency, string host, int port)
			{
				Dependency = dependency;
				Host = host;
				Port = port;
			}

			public Dependency Dependency { get; }
			public string Host { get; }
			public int Port { get; }
		}

		public sealed class Named<T>
		{
			public Named(string name) => Name = name;
			public string Name { get; }
		}

		public sealed class Pair
		{
			public Pair(string first, string second) { }
		}

		public sealed class Initialized : IInitializable
		{
			private readonly List<string> _order;
			public Initialized(List<string> order) => _order = order;
			public void Initialize() => _order.Add("initialize");
		}

		public sealed class Resource : IDisposable
		{
			public bool Disposed { get; private set; }
			public void Dispose() => Disposed = true;
		}
	}
}
