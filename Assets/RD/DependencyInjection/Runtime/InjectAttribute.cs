using System;
using UnityEngine.Scripting;

namespace RD.DependencyInjection
{
	/// <summary>
	/// Selects a constructor or marks an injection method. Derives from <see cref="PreserveAttribute"/>, so managed code
	/// stripping keeps the marked members.
	/// </summary>
	[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method, Inherited = false)]
	public sealed class InjectAttribute : PreserveAttribute
	{
	}

	[AttributeUsage(AttributeTargets.Parameter)]
	public sealed class InjectKeyAttribute : Attribute
	{
		public InjectKeyAttribute(object key) => Key = key ?? throw new ArgumentNullException(nameof(key));
		public object Key { get; }
	}
}
