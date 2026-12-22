using System;

namespace RD.DependencyInjection
{
	public sealed partial class Container
	{
		internal TResult InvokeFactory<TArgument, TResult>(IObjectResolver resolver,
			Func<TArgument, TResult> create, TArgument argument) where TResult : class
		{
			EnsureAlive();
			CheckRequestScope();
			FactoryResolver factory = (FactoryResolver)resolver;
			bool singleton = factory.Singleton || _tree.Frames.Count != 0 && _tree.Frames[^1].Singleton;
			Frame frame = new Frame(this, factory.Registration, singleton);
			CheckCycle(_tree.Frames, frame);
			_tree.Frames.Add(frame);
			try
			{
				TResult result = create(argument);
				if (result == null || result is UnityEngine.Object unityObject && unityObject == null)
				{
					throw Failure("Invalid runtime factory result.");
				}
				return result;
			}
			catch (Exception exception)
			{
				AttachPath(exception);
				throw;
			}
			finally
			{
				_tree.Frames.RemoveAt(_tree.Frames.Count - 1);
			}
		}

		internal sealed class FactoryResolver : IObjectResolver
		{
			private readonly Container _scope;
			internal Container Scope => _scope;
			internal bool Singleton { get; }
			internal Registration Registration => _registration != null && _registration.TryGetTarget(out Registration registration)
				? registration : throw new ObjectDisposedException(_scope.Name);
			private readonly WeakReference<Registration> _registration;

			internal FactoryResolver(Container scope, bool singleton, Registration registration)
			{
				_scope = scope;
				Singleton = singleton;
				_registration = registration == null ? null : new WeakReference<Registration>(registration);
			}

			public T Resolve<T>(object key = null) => (T)Resolve(typeof(T), key);

			public object Resolve(Type serviceType, object key = null) =>
				_scope.ResolveCore(GetKey(serviceType, key), Singleton, false, out _);

			public bool TryResolve<T>(out T value, object key = null)
			{
				bool found = TryResolve(typeof(T), out object result, key);
				value = found ? (T)result : default;
				return found;
			}

			public bool TryResolve(Type serviceType, out object value, object key = null)
			{
				value = _scope.ResolveCore(GetKey(serviceType, key), Singleton, true, out bool found);
				return found;
			}

			public bool IsRegistered<T>(object key = null) => IsRegistered(typeof(T), key);
			public bool IsRegistered(Type serviceType, object key = null) => _scope.IsRegistered(serviceType, key);
		}
	}
}
