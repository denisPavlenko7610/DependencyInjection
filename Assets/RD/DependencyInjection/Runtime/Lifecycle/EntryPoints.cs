using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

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

	/// <summary>
	/// Asynchronous start at Unity Start. The token is cancelled when the scope closes. Exceptions other than that
	/// cancellation are reported like other entry point failures.
	/// </summary>
	public interface IAsyncStartable
	{
		Awaitable StartAsync(CancellationToken cancellation);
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
			    !typeof(IAsyncStartable).IsAssignableFrom(type) && !typeof(ITickable).IsAssignableFrom(type) &&
			    !typeof(IFixedTickable).IsAssignableFrom(type) && !typeof(ILateTickable).IsAssignableFrom(type))
			{
				throw new ArgumentException($"Entry point '{type}' must implement a lifecycle interface.");
			}
			return Register<T>(Lifetime.Scoped).EntryPoint();
		}
	}

	public sealed partial class Container
	{
		private readonly List<object> _entryPoints = new();
		private readonly List<IStartable> _startables = new();
		private readonly List<IAsyncStartable> _asyncStartables = new();
		private readonly List<ITickable> _tickables = new();
		private readonly List<IFixedTickable> _fixedTickables = new();
		private readonly List<ILateTickable> _lateTickables = new();
		private CancellationTokenSource _cancellation;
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
			if (instance is IStartable startable)
			{
				_startables.Add(startable);
			}
			if (instance is IAsyncStartable asyncStartable)
			{
				_asyncStartables.Add(asyncStartable);
			}
			if (instance is ITickable tickable)
			{
				_tickables.Add(tickable);
			}
			if (instance is IFixedTickable fixedTickable)
			{
				_fixedTickables.Add(fixedTickable);
			}
			if (instance is ILateTickable lateTickable)
			{
				_lateTickables.Add(lateTickable);
			}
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
			switch (phase)
			{
				case Lifecycle.Start:
					for (int index = 0; !_disposed && index < _startables.Count; index++)
					{
						try
						{
							_startables[index].Start();
						}
						catch (Exception exception)
						{
							report(exception);
						}
					}
					for (int index = 0; !_disposed && index < _asyncStartables.Count; index++)
					{
						_cancellation ??= new CancellationTokenSource();
						StartAsync(_asyncStartables[index], _cancellation, report);
					}
					break;
				case Lifecycle.Update:
					for (int index = 0; !_disposed && index < _tickables.Count; index++)
					{
						try
						{
							_tickables[index].Tick();
						}
						catch (Exception exception)
						{
							report(exception);
						}
					}
					break;
				case Lifecycle.FixedUpdate:
					for (int index = 0; !_disposed && index < _fixedTickables.Count; index++)
					{
						try
						{
							_fixedTickables[index].FixedTick();
						}
						catch (Exception exception)
						{
							report(exception);
						}
					}
					break;
				case Lifecycle.LateUpdate:
					for (int index = 0; !_disposed && index < _lateTickables.Count; index++)
					{
						try
						{
							_lateTickables[index].LateTick();
						}
						catch (Exception exception)
						{
							report(exception);
						}
					}
					break;
			}
		}

		private static async void StartAsync(IAsyncStartable entry, CancellationTokenSource cancellation,
			Action<Exception> report)
		{
			try
			{
				Awaitable operation = entry.StartAsync(cancellation.Token)
					?? throw new InvalidOperationException($"'{entry.GetType()}.StartAsync' returned null.");
				await operation;
			}
			catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
			{
			}
			catch (Exception exception)
			{
				report(exception);
			}
		}

		private void ReleaseEntryPoints()
		{
			_entryPoints.Clear();
			_startables.Clear();
			_asyncStartables.Clear();
			_tickables.Clear();
			_fixedTickables.Clear();
			_lateTickables.Clear();
		}

		private void CancelEntryPoints()
		{
			if (_cancellation == null)
			{
				return;
			}
			try
			{
				_cancellation.Cancel();
			}
			finally
			{
				_cancellation.Dispose();
				_cancellation = null;
			}
		}
	}
}
