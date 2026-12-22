using VContainer;

// Plain VContainer call syntax: its source generator finds registered types only in this form.
internal static class VcSetup
{
	internal static IObjectResolver Root()
	{
		var builder = new ContainerBuilder();
		builder.Register<Leaf>(Lifetime.Singleton);
		builder.Register<ScopedService>(Lifetime.Scoped);
		builder.Register<Empty>(Lifetime.Transient);
		builder.Register<Three>(Lifetime.Transient);
		builder.Register<Branch>(Lifetime.Transient);
		builder.Register<Graph>(Lifetime.Transient);
		builder.Register<A>(Lifetime.Singleton);
		builder.Register<B>(Lifetime.Singleton);
		builder.Register<IItem, Item1>(Lifetime.Singleton);
		builder.Register<IItem, Item2>(Lifetime.Singleton);
		builder.Register<IItem, Item3>(Lifetime.Singleton);
		return builder.Build();
	}

	internal static void Child(IContainerBuilder builder)
	{
		builder.Register<C>(Lifetime.Scoped);
		builder.Register<D>(Lifetime.Scoped);
		builder.Register<E>(Lifetime.Scoped);
	}
}
