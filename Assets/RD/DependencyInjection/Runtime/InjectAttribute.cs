using System;

namespace RD.DependencyInjection
{
	[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method, Inherited = false)]
	public sealed class InjectAttribute : Attribute
	{
	}

	[AttributeUsage(AttributeTargets.Parameter)]
	public sealed class InjectKeyAttribute : Attribute
	{
		public InjectKeyAttribute(object key) => Key = key ?? throw new ArgumentNullException(nameof(key));
		public object Key { get; }
	}
}
