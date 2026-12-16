using System;
using System.Collections.Generic;

namespace RD.DependencyInjection
{
	public interface IInitializable
	{
		void Initialize();
	}

	public interface IStartable
	{
		void Start();
	}

	public interface ITickable
	{
		void Tick();
	}

	public interface IFixedTickable
	{
		void FixedTick();
	}

	public interface ILateTickable
	{
		void LateTick();
	}

	internal enum Lifecycle
	{
		Initialize,
		Start,
		Update,
		FixedUpdate,
		LateUpdate
	}

	public sealed partial class ContainerBuilder
	{
		public RegistrationBuilder RegisterEntryPoint<T>() where T : class
		{
			Type type = typeof(T);
			if (!typeof(IInitializable).IsAssignableFrom(type) && !typeof(IStartable).IsAssignableFrom(type) &&
			    !typeof(ITickable).IsAssignableFrom(type) && !typeof(IFixedTickable).IsAssignableFrom(type) &&
			    !typeof(ILateTickable).IsAssignableFrom(type))
			{
				throw new ArgumentException($"Entry point '{type}' must implement a lifecycle interface.");
			}
			return Register<T>(Lifetime.Scoped).EntryPoint();
		}
	}

	public sealed partial class Container
	{
		private readonly List<object> _entryPoints = new();
		private bool _entryPointsStarted;

		private void AddEntryPoint(object instance)
		{
			foreach (object item in _entryPoints)
			{
				if (ReferenceEquals(instance, item))
				{
					return;
				}
			}
			_entryPoints.Add(instance);
		}

		private void InitializeEntryPoints()
		{
			foreach (object entryPoint in _entryPoints)
			{
				(entryPoint as IInitializable)?.Initialize();
			}
		}

		internal void RunEntryPoints(Lifecycle phase, Action<Exception> report)
		{
			if (_disposed)
			{
				return;
			}
			if (!_entryPointsStarted)
			{
				if (phase != Lifecycle.Start)
				{
					return;
				}
				_entryPointsStarted = true;
			}
			for (int index = 0; !_disposed && index < _entryPoints.Count; index++)
			{
				object entry = _entryPoints[index];
				try
				{
					switch (phase)
					{
						case Lifecycle.Start:
							(entry as IStartable)?.Start();
							break;
						case Lifecycle.Update:
							(entry as ITickable)?.Tick();
							break;
						case Lifecycle.FixedUpdate:
							(entry as IFixedTickable)?.FixedTick();
							break;
						case Lifecycle.LateUpdate:
							(entry as ILateTickable)?.LateTick();
							break;
					}
				}
				catch (Exception exception)
				{
					report(exception);
				}
			}
		}
	}
}
