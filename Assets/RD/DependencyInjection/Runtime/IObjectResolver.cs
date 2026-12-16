using System;

namespace RD.DependencyInjection
{
	public interface IObjectResolver
	{
		T Resolve<T>(object key = null);
		object Resolve(Type serviceType, object key = null);
		bool TryResolve<T>(out T value, object key = null);
		bool TryResolve(Type serviceType, out object value, object key = null);
		bool IsRegistered<T>(object key = null);
		bool IsRegistered(Type serviceType, object key = null);
	}
}